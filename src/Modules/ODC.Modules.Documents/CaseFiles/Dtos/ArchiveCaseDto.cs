using ODC.Modules.Documents.CaseFiles.Domain;

namespace ODC.Modules.Documents.CaseFiles.Dtos;

/// <summary>
/// The case in its archive package.
/// </summary>
/// <param name="Year">The year.</param>
/// <param name="Index">The index.</param>
/// <param name="Title">The title.</param>
/// <param name="UnitName">The unit that keeps it.</param>
/// <param name="RetentionKind">How the retention period is set.</param>
/// <param name="RetentionYears">The period in years.</param>
/// <param name="ScheduleReference">The article of the schedule of documents.</param>
/// <param name="ClosedAt">When it was closed.</param>
/// <param name="RetainUntil">The last day it must be kept.</param>
internal sealed record ArchiveCaseDto(
    int Year,
    string Index,
    string Title,
    string UnitName,
    CaseRetentionKind RetentionKind,
    int? RetentionYears,
    string? ScheduleReference,
    DateTimeOffset? ClosedAt,
    DateOnly? RetainUntil);
