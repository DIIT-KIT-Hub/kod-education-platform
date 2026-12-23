using System.Security.Cryptography.X509Certificates;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// The certificates that protect the Data Protection keys of the installation (<c>DataProtection:CertificatePath</c> with
/// its password, and <c>DataProtection:PreviousCertificates</c>). They are kept apart from the databases, so they are also
/// what opens a backup of the platform when the server is lost (<see cref="Tenancy.Databases.PlatformBackups"/>).
/// </summary>
/// <param name="Current">The certificate new keys are encrypted with (none: not configured).</param>
/// <param name="Previous">The certificates that still decrypt older ones.</param>
internal sealed record KeyProtectionCertificates(X509Certificate2? Current, IReadOnlyList<X509Certificate2> Previous)
{
    /// <summary>
    /// Loads the configured certificates (PFX files, their paths relative to the content root).
    /// </summary>
    /// <param name="configuration">The configuration.</param>
    /// <param name="environment">The host environment.</param>
    /// <returns>The certificates.</returns>
    public static KeyProtectionCertificates Load(IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);
        var path = configuration["DataProtection:CertificatePath"];
        if (string.IsNullOrWhiteSpace(path))
        {
            return new KeyProtectionCertificates(null, []);
        }

        return new KeyProtectionCertificates(
            LoadCertificate(path, configuration["DataProtection:CertificatePassword"]),
            [
                .. configuration.GetSection("DataProtection:PreviousCertificates").GetChildren()
                    .Where(static entry => !string.IsNullOrWhiteSpace(entry["Path"]))
                    .Select(entry => LoadCertificate(entry["Path"]!, entry["Password"])),
            ]);

        // Loads a PFX file relative to the content root.
        X509Certificate2 LoadCertificate(string file, string? password) => X509CertificateLoader.LoadPkcs12FromFile(
            Path.GetFullPath(file, environment.ContentRootPath),
            password,
            X509KeyStorageFlags.EphemeralKeySet);
    }

    /// <summary>
    /// Lists every certificate, the current one first.
    /// </summary>
    /// <returns>The certificates.</returns>
    public IEnumerable<X509Certificate2> List() => Current is null ? [] : [Current, .. Previous];
}
