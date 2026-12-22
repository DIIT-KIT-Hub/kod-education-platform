using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Tenancy.Databases;

namespace ODC.Platform.UnitTests.Infrastructure.Tenancy;

/// <summary>
/// What opens a backup of the platform (audit DB-06): only a certificate of the installation that made it, and only the
/// very files its signed manifest lists. The backup and the restore on a real server: the integration tests'
/// <c>PlatformBackupTests</c>.
/// </summary>
public sealed class PlatformBackupTests
{
    [Fact]
    public async Task A_backup_opens_with_the_certificate_it_was_made_with_also_after_that_was_replaced()
    {
        using var folder = new TemporaryFolder();
        using var certificate = NewCertificate();
        using var newer = NewCertificate();
        var (id, key) = await WriteAsync(folder.Path, certificate);

        foreach (var certificates in (KeyProtectionCertificates[])[new(certificate, []), new(newer, [certificate])])
        {
            var (manifest, opened, files) = await PlatformBackups.OpenAsync(folder.Path, certificates, TestContext.Current.CancellationToken);
            await files.DisposeAsync();
            Assert.Equal(id, manifest.BackupId);
            Assert.Equal(key, opened);
        }
    }

    [Fact]
    public async Task Another_certificate_or_a_changed_backup_is_refused()
    {
        using var folder = new TemporaryFolder();
        using var other = new TemporaryFolder();
        using var certificate = NewCertificate();
        using var stranger = NewCertificate();
        var certificates = new KeyProtectionCertificates(certificate, []);
        await WriteAsync(folder.Path, certificate);
        await WriteAsync(other.Path, certificate);

        await AssertRefusedAsync("no signature of this installation's certificate", folder.Path, new KeyProtectionCertificates(stranger, []));
        await AssertRefusedAsync("DataProtection:CertificatePath", folder.Path, new KeyProtectionCertificates(null, []));

        // Somebody who knows the certificate's public part encrypts a backup of their own for it: nobody signed it.
        await WriteAsync(other.Path + "-forged", stranger, encryptFor: certificate);
        await AssertRefusedAsync("no signature of this installation's certificate", other.Path + "-forged", certificates);
        Directory.Delete(other.Path + "-forged", recursive: true);

        foreach (var part in (string[])[OrganizationBackups.DumpFile, OrganizationBackups.FilesFile])
        {
            var path = Path.Combine(folder.Path, part);
            var own = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
            var changed = own.ToArray();
            changed[^1] ^= 1;
            await File.WriteAllBytesAsync(path, changed, TestContext.Current.CancellationToken);
            await AssertRefusedAsync($"{part} is not the file this backup was written with", folder.Path, certificates);
            await File.WriteAllBytesAsync(path, own, TestContext.Current.CancellationToken);
        }

        File.Copy(Path.Combine(other.Path, OrganizationBackups.ManifestFile), Path.Combine(folder.Path, OrganizationBackups.ManifestFile), overwrite: true);
        await AssertRefusedAsync("no signature of this installation's certificate", folder.Path, certificates);
    }

    /// <summary>
    /// Makes a self-signed certificate like the one of Data Protection.
    /// </summary>
    /// <returns>The certificate with its key.</returns>
    private static X509Certificate2 NewCertificate()
    {
        using var rsa = RSA.Create(2048);
        return new CertificateRequest("CN=ODC Data Protection (tests)", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
    }

    /// <summary>
    /// Writes a backup of the platform as the cabinet does.
    /// </summary>
    /// <param name="folder">The folder (created when missing).</param>
    /// <param name="certificate">The certificate that signs it.</param>
    /// <param name="encryptFor">The certificate its key is encrypted for (none: the same).</param>
    /// <returns>Its identifier and key.</returns>
    private static async Task<(Guid Id, byte[] Key)> WriteAsync(string folder, X509Certificate2 certificate, X509Certificate2? encryptFor = null)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        Directory.CreateDirectory(folder);
        var id = Guid.NewGuid();
        var key = EncryptedFile.NewKey();
        await using (var target = File.Create(Path.Combine(folder, OrganizationBackups.DumpFile)))
        {
            await EncryptedFile.EncryptAsync(new MemoryStream(new byte[100_000]), target, key, BackupFolder.DumpBinding(id), cancellationToken);
        }

        await using (var zip = File.Create(Path.Combine(folder, OrganizationBackups.FilesFile)))
        {
            using var archive = new ZipArchive(zip, ZipArchiveMode.Create);
            await using var content = await archive.CreateEntry("tickets/a.bin").OpenAsync(cancellationToken);
            await content.WriteAsync("encrypted already"u8.ToArray(), cancellationToken);
        }

        await PlatformBackups.WriteManifestAsync(
            folder,
            new PlatformBackupManifest(
                PlatformBackups.Format,
                id,
                "odc",
                "20261222000000_InitialCreate",
                new DateTimeOffset(2026, 12, 22, 3, 0, 0, TimeSpan.Zero),
                PlatformBackups.WrapKey(encryptFor ?? certificate, key),
                PlatformBackups.FingerprintOf(certificate),
                [await BackupFolder.DescribeAsync(folder, OrganizationBackups.DumpFile, cancellationToken), await BackupFolder.DescribeAsync(folder, OrganizationBackups.FilesFile, cancellationToken)]),
            certificate,
            cancellationToken);
        return (id, key);
    }

    /// <summary>
    /// Expects a backup to be refused.
    /// </summary>
    /// <param name="reason">A part of the reason.</param>
    /// <param name="folder">The folder.</param>
    /// <param name="certificates">The certificates.</param>
    /// <returns>A task.</returns>
    private static async Task AssertRefusedAsync(string reason, string folder, KeyProtectionCertificates certificates)
    {
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => PlatformBackups.OpenAsync(folder, certificates, TestContext.Current.CancellationToken));
        Assert.Contains(reason, refused.Message, StringComparison.Ordinal);
    }
}
