using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Dtos;

namespace ODC.Modules.Documents.CaseFiles.Queries.GetCaseFile;

/// <summary>
/// A case with what the user may do with it.
/// </summary>
/// <param name="Id">The case.</param>
/// <param name="Year">The year.</param>
/// <param name="Index">The index.</param>
/// <param name="Title">The title.</param>
/// <param name="OrganizationUnitId">The unit that keeps it.</param>
/// <param name="UnitName">The name of the unit.</param>
/// <param name="RetentionKind">How the retention period is set.</param>
/// <param name="RetentionYears">The period in years.</param>
/// <param name="ScheduleReference">The article of the schedule of documents.</param>
/// <param name="Notes">Notes.</param>
/// <param name="State">The state.</param>
/// <param name="DocumentCount">How many documents it holds, or held before they were destroyed.</param>
/// <param name="ClosedAt">When it was closed.</param>
/// <param name="ClosedByName">Who closed it.</param>
/// <param name="RetainUntil">The last day its documents must be kept.</param>
/// <param name="HasExpired">Whether that day has passed.</param>
/// <param name="TransferredAt">When it was handed over to the archive.</param>
/// <param name="TransferredByName">Who handed it over.</param>
/// <param name="ActId">The act of destruction that names it, for whoever works with the acts.</param>
/// <param name="ActName">The number of the act.</param>
/// <param name="DestroyedAt">When its documents were destroyed.</param>
/// <param name="IsHeld">Whether a legal hold forbids to destroy it.</param>
/// <param name="Holds">The holds with their reasons, for whoever keeps the case or decides on its destruction.</param>
/// <param name="CanKeep">Whether the user keeps it: changes, closes, hands over and downloads it.</param>
/// <param name="CanHold">Whether the user may place and lift legal holds on it.</param>
/// <param name="Revision">The revision a change of the case names.</param>
public sealed record CaseFileDetailsDto(
    Guid Id,
    int Year,
    string Index,
    string Title,
    Guid OrganizationUnitId,
    string UnitName,
    CaseRetentionKind RetentionKind,
    int? RetentionYears,
    string? ScheduleReference,
    string? Notes,
    CaseFileState State,
    int DocumentCount,
    DateTimeOffset? ClosedAt,
    string? ClosedByName,
    DateOnly? RetainUntil,
    bool HasExpired,
    DateTimeOffset? TransferredAt,
    string? TransferredByName,
    Guid? ActId,
    string? ActName,
    DateTimeOffset? DestroyedAt,
    bool IsHeld,
    IReadOnlyList<LegalHoldDto> Holds,
    bool CanKeep,
    bool CanHold,
    string Revision);
