using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ODC.Processing.Core.Security;

namespace ODC.IntegrationTests.Hosting;

/// <summary>
/// The certificates of the channel between the web process and the authentication server, made for the run by an authority
/// of its own, as <c>deploy/stack/stack-setup.sh</c> makes them: the server's for the name <see cref="ServerName"/>, the web
/// process's with the common name <see cref="ClientName"/>.
/// </summary>
/// <param name="folder">The folder of the files.</param>
internal sealed class BackChannelCertificates(string folder) : IDisposable
{
    /// <summary>
    /// The name the web process reaches the authentication server by.
    /// </summary>
    public const string ServerName = "auth";

    /// <summary>
    /// The name of the web process.
    /// </summary>
    public const string ClientName = "odc-web";

    /// <summary>
    /// The certificate the web process shows, once <see cref="WriteAsync"/> made it.
    /// </summary>
    private X509Certificate2? _client;

    /// <summary>
    /// Gets the file of the authority.
    /// </summary>
    public string AuthorityPath => Path.Combine(folder, "back-channel-ca.pem");

    /// <summary>
    /// Gets the file of the server's certificate.
    /// </summary>
    public string ServerPath => Path.Combine(folder, "back-channel-server.pem");

    /// <summary>
    /// Gets the file of the server's key.
    /// </summary>
    public string ServerKeyPath => Path.Combine(folder, "back-channel-server-key.pem");

    /// <summary>
    /// Gets the file of the web process's certificate.
    /// </summary>
    public string ClientPath => Path.Combine(folder, "back-channel-client.pem");

    /// <summary>
    /// Gets the file of the web process's key.
    /// </summary>
    public string ClientKeyPath => Path.Combine(folder, "back-channel-client-key.pem");

    /// <summary>
    /// Gets the certificate the web process shows.
    /// </summary>
    public X509Certificate2 Client => _client ?? throw new InvalidOperationException("The certificates were not written yet.");

    /// <summary>
    /// Makes the certificates and writes their files.
    /// </summary>
    /// <returns>A task.</returns>
    public async Task WriteAsync()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=ODC back channel (tests)", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: false, 0, critical: true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, critical: true));
        using var authority = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-2), DateTimeOffset.UtcNow.AddDays(120));
        await File.WriteAllTextAsync(AuthorityPath, authority.ExportCertificatePem(), TestContext.Current.CancellationToken);
        await IssueAsync(authority, ServerName, PinnedAuthority.ServerUsage, ServerPath, ServerKeyPath);
        await IssueAsync(authority, ClientName, PinnedAuthority.ClientUsage, ClientPath, ClientKeyPath);
        _client = X509CertificateLoader.LoadCertificateFromFile(ClientPath);
    }

    /// <inheritdoc />
    public void Dispose() => _client?.Dispose();

    /// <summary>
    /// Issues a certificate and writes it with its key.
    /// </summary>
    /// <param name="authority">The authority.</param>
    /// <param name="name">The common name and the DNS name.</param>
    /// <param name="usage">What it is for.</param>
    /// <param name="certificatePath">The file of the certificate.</param>
    /// <param name="keyPath">The file of its key.</param>
    /// <returns>A task.</returns>
    private static async Task IssueAsync(X509Certificate2 authority, string name, string usage, string certificatePath, string keyPath)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: false, hasPathLengthConstraint: false, 0, critical: true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(usage)], critical: false));
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(name);
        request.CertificateExtensions.Add(names.Build());
        using var certificate = request.Create(authority, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(90), RandomNumberGenerator.GetBytes(16));
        await File.WriteAllTextAsync(certificatePath, certificate.ExportCertificatePem(), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(keyPath, key.ExportPkcs8PrivateKeyPem(), TestContext.Current.CancellationToken);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(keyPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }
}
