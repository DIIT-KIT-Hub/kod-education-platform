namespace ODC.Platform.Infrastructure.Validation;

/// <summary>
/// The conclusion about one time-stamp of a signature, in the tool's own terms.
/// </summary>
/// <param name="Indication">Its indication (<c>PASSED</c>, <c>INDETERMINATE</c>, <c>FAILED</c>).</param>
/// <param name="CertificateSha256">The SHA-256 of the certificate of the service that made it (lower-case hexadecimal), if the tool found one.</param>
/// <param name="Qualification">What the tool calls its qualification (<c>QTSA</c>, <c>TSA</c>, <c>N/A</c>).</param>
/// <param name="Time">The time it states.</param>
public sealed record EuropeanTimeStamp(string Indication, string? CertificateSha256 = null, string? Qualification = null, DateTimeOffset? Time = null);
