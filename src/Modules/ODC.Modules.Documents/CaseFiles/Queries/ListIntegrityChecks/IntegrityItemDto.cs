using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Dtos;

namespace ODC.Modules.Documents.CaseFiles.Queries.ListIntegrityChecks;

/// <summary>
/// A filed document in the report of long-term keeping.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="RegistrationNumber">The registration number.</param>
/// <param name="Title">The title, when the user sees the document.</param>
/// <param name="CaseFile">The case.</param>
/// <param name="Failure">What the last check found wrong.</param>
/// <param name="FailedAt">When it was found.</param>
/// <param name="AcknowledgedAt">When somebody acknowledged it.</param>
/// <param name="CheckedAt">When its files were last checked.</param>
/// <param name="VerifiableUntil">Until when its signatures can be verified by the certificates they carry.</param>
public sealed record IntegrityItemDto(
    Guid DocumentId,
    string? RegistrationNumber,
    string? Title,
    CaseFileRefDto CaseFile,
    IntegrityFailure? Failure,
    DateTimeOffset? FailedAt,
    DateTimeOffset? AcknowledgedAt,
    DateTimeOffset? CheckedAt,
    DateTimeOffset? VerifiableUntil);
