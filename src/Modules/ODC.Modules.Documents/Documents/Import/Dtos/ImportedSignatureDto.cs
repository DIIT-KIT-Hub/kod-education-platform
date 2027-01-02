using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Import.Domain;

namespace ODC.Modules.Documents.Documents.Import.Dtos;

/// <summary>
/// A signature made outside the cabinet, as the server found it.
/// </summary>
/// <param name="SignerName">Whom the certificate names.</param>
/// <param name="Organization">Their organization.</param>
/// <param name="TaxId">The last digits of the taxpayer number, the rest masked.</param>
/// <param name="Issuer">Who issued the certificate.</param>
/// <param name="SerialNumber">Its serial number.</param>
/// <param name="ValidFrom">When it begins to be valid.</param>
/// <param name="ValidTo">When it ends.</param>
/// <param name="IsSeal">Whether it is an electronic seal.</param>
/// <param name="Level">The level, if it could be told.</param>
/// <param name="SignedAt">The time of signing, if the file tells one.</param>
/// <param name="TimeSource">What tells that time.</param>
/// <param name="Verdict">The verdict.</param>
/// <param name="Reason">Why it is not simply valid.</param>
/// <param name="European">The check by the trusted lists of the EU, for a signature that is checked so; it is a tool's conclusion, not
/// the cabinet's.</param>
public sealed record ImportedSignatureDto(
    string SignerName,
    string? Organization,
    string? TaxId,
    string Issuer,
    string SerialNumber,
    DateTimeOffset? ValidFrom,
    DateTimeOffset? ValidTo,
    bool IsSeal,
    string? Level,
    DateTimeOffset? SignedAt,
    ImportTimeSource TimeSource,
    ImportVerdict Verdict,
    ImportReason Reason,
    EuropeanCheckDto? European = null)
{
    /// <summary>
    /// Describes what an inspection found.
    /// </summary>
    /// <param name="found">The finding.</param>
    /// <returns>The signature.</returns>
    internal static ImportedSignatureDto Of(ImportedSignatureFindings found)
        => Of(found.Certificate, found.IsSeal, found.Level, (found.SignedAt, found.TimeSource), (found.Verdict, found.Reason));

    /// <summary>
    /// Describes a kept signature.
    /// </summary>
    /// <param name="kept">The signature.</param>
    /// <returns>The same for an answer.</returns>
    internal static ImportedSignatureDto Of(ImportedSignature kept)
        => Of(kept.Certificate, kept.IsSeal, kept.Level, (kept.SignedAt, kept.TimeSource), (kept.Verdict, kept.Reason)) with { European = EuropeanCheckDto.Of(kept) };

    /// <summary>
    /// Puts the parts together.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="isSeal">Whether it is a seal.</param>
    /// <param name="level">The level.</param>
    /// <param name="time">The time and what tells it.</param>
    /// <param name="judgement">The verdict and its reason.</param>
    /// <returns>The whole.</returns>
    private static ImportedSignatureDto Of(SignerCertificate certificate, bool isSeal, string? level, (DateTimeOffset? At, ImportTimeSource Source) time, (ImportVerdict Verdict, ImportReason Reason) judgement)
        => new(
            certificate.SubjectFullName,
            certificate.SubjectOrganization,
            certificate.SubjectTaxId,
            certificate.IssuerName,
            certificate.SerialNumber,
            certificate.ValidFrom,
            certificate.ValidTo,
            isSeal,
            level,
            time.At,
            time.Source,
            judgement.Verdict,
            judgement.Reason);
}
