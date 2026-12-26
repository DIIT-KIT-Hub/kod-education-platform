using System.Security.Cryptography.X509Certificates;

namespace ODC.Processing.Core.Security;

/// <summary>
/// Decides who may speak with a server of the cabinet's own processes (the processing service, the authentication server): a
/// client whose certificate the configured authority issued for clients, in force now, with one of the allowed common names.
/// The authorities of the system count for nothing.
/// </summary>
/// <param name="authority">The authority (disposed of with the gate).</param>
/// <param name="allowed">The common names, compared exactly.</param>
public sealed class ClientGate(PinnedAuthority authority, IEnumerable<string> allowed) : IDisposable
{
    /// <summary>
    /// The allowed names.
    /// </summary>
    private readonly HashSet<string> _allowed = new(allowed, StringComparer.Ordinal);

    /// <summary>
    /// Finds the client a certificate belongs to.
    /// </summary>
    /// <param name="certificate">The certificate shown, if any.</param>
    /// <returns>Its name, or <see langword="null"/> when it is not let in.</returns>
    public string? Admit(X509Certificate2? certificate)
        => certificate is not null
            && PemCertificates.CommonNameOf(certificate) is { } name
            && _allowed.Contains(name)
            && authority.HasIssued(certificate, PinnedAuthority.ClientUsage)
                ? name
                : null;

    /// <summary>
    /// The rules the platform's own check of the certificate goes by: nothing is downloaded during a handshake.
    /// </summary>
    /// <returns>A new policy.</returns>
    public X509ChainPolicy Policy() => authority.PolicyFor(PinnedAuthority.ClientUsage);

    /// <inheritdoc />
    public void Dispose() => authority.Dispose();
}
