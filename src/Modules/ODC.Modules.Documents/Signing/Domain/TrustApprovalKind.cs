namespace ODC.Modules.Documents.Signing.Domain;

/// <summary>
/// What an operator's approval of a trust list trusts (<see cref="TrustApproval"/>).
/// </summary>
public enum TrustApprovalKind
{
    /// <summary>
    /// A CA certificate: an anchor of the signers' chains (its SHA-256 fingerprint, upper-case hex).
    /// </summary>
    Certificate,

    /// <summary>
    /// A server of a provider the relay and the IIT library may contact (its DNS name, lower case).
    /// </summary>
    Host,

    /// <summary>
    /// A whole provider list (<c>CAs.json</c>) as the operator reviewed it (its SHA-256, lower-case hex).
    /// </summary>
    Providers,
}
