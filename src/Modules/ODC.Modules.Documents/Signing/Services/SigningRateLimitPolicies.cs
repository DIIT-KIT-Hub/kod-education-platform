using ODC.Modules.Documents.Signing.Options;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The names of the rate limit policies of signing.
/// </summary>
internal static class SigningRateLimitPolicies
{
    /// <summary>
    /// The messages of the signing relay: at most <see cref="SigningRateLimitOptions.EuSignProxy"/> per person in a minute.
    /// </summary>
    public const string EuSignProxy = "eusign-proxy";

    /// <summary>
    /// The messages of the relay of people without an account: at most
    /// <see cref="PublicSigningOptions.RequestsPerAddress"/> from one client address in a minute.
    /// </summary>
    public const string VisitorEuSignProxy = "visitor-eusign-proxy";

    /// <summary>
    /// The files the signing tool keeps: one person has at most <c>Signing:SignedFiles:ConcurrentSavesPerPerson</c> saves
    /// under way.
    /// </summary>
    public const string SignedFiles = "signed-files";

    /// <summary>
    /// The confirmations of a taxpayer number: one person confirms at most
    /// <see cref="SigningRateLimitOptions.TaxNumberConfirmations"/> times an hour, since every attempt verifies a signature
    /// on the server.
    /// </summary>
    public const string TaxNumberConfirmations = "tax-number-confirmations";
}
