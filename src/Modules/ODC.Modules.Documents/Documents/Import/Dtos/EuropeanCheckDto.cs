using ODC.Modules.Documents.Documents.Import.Domain;

namespace ODC.Modules.Documents.Documents.Import.Dtos;

/// <summary>
/// The check of an imported signature by the trusted lists of the EU: what the report of a tool outside the cabinet concluded, in
/// its own terms. It is not a verdict of the cabinet.
/// </summary>
/// <param name="State">Whether the check was made.</param>
/// <param name="Indication">The main indication of ETSI EN 319 102-1, as the report names it.</param>
/// <param name="SubIndication">Its sub-indication.</param>
/// <param name="Qualification">What the report calls the qualification.</param>
/// <param name="Level">The format with the level.</param>
/// <param name="SignedAt">The signing time the report gives.</param>
/// <param name="TimeSource">What tells that time.</param>
public sealed record EuropeanCheckDto(
    EuropeanCheckState State,
    string? Indication,
    string? SubIndication,
    string? Qualification,
    string? Level,
    DateTimeOffset? SignedAt,
    ImportTimeSource? TimeSource)
{
    /// <summary>
    /// Describes the check of a kept signature.
    /// </summary>
    /// <param name="signature">The signature.</param>
    /// <returns>The check, or <see langword="null"/> for a signature that is not checked so.</returns>
    internal static EuropeanCheckDto? Of(ImportedSignature signature)
        => signature.EuropeanCheck is { } state
            ? new EuropeanCheckDto(
                state,
                signature.EuropeanIndication,
                signature.EuropeanSubIndication,
                signature.EuropeanQualification,
                signature.EuropeanLevel,
                signature.EuropeanSignedAt,
                signature.EuropeanTimeSource)
            : null;
}
