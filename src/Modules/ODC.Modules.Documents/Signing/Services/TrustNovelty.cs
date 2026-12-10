namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// What a downloaded trust list brings that nobody trusted before (<see cref="TrustDecisions"/>): CA certificates and
/// servers of providers that are neither in the copy shipped with the application, nor in the current list, nor
/// approved by the operator. A list that brings anything is held until the operator approves it.
/// </summary>
/// <param name="Certificates">The SHA-256 fingerprints of the new CA certificates.</param>
/// <param name="Hosts">The new servers (lower-case DNS names).</param>
internal sealed record TrustNovelty(IReadOnlySet<string> Certificates, IReadOnlySet<string> Hosts)
{
    /// <summary>
    /// Gets a value indicating whether the list brings nothing new (it may become current at once).
    /// </summary>
    public bool IsEmpty => Certificates.Count == 0 && Hosts.Count == 0;
}
