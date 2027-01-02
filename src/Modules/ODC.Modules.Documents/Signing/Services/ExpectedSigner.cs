namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Whose key a signature of a person without an account must be made with: the author of the document named the numbers, and
/// the certificate is that of the proof once there is one.
/// </summary>
/// <param name="TaxNumber">The taxpayer number (РНОКПП) the certificate must carry, or <see langword="null"/> when it was not named.</param>
/// <param name="Edrpou">The code of the organization (ЄДРПОУ) the certificate must carry, or <see langword="null"/>.</param>
/// <param name="Issuer">The issuer of the certificate the person proved who they are with, or <see langword="null"/> before it.</param>
/// <param name="SerialNumber">The serial number of that certificate.</param>
/// <param name="EuropeanIdentifier">
/// The identifier a certificate issued in the EU must carry (<see cref="Documents.Domain.EuropeanIdentifier"/>), or <see langword="null"/>.
/// Neither number is named then, and the certificate need not be the very one of the proof: a provider of remote signatures
/// issues a new one for every signature, to the same person.
/// </param>
internal sealed record ExpectedSigner(string? TaxNumber, string? Edrpou, string? Issuer = null, string? SerialNumber = null, string? EuropeanIdentifier = null);
