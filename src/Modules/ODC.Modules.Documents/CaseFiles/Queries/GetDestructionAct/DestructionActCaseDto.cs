using ODC.Modules.Documents.CaseFiles.Domain;

namespace ODC.Modules.Documents.CaseFiles.Queries.GetDestructionAct;

/// <summary>
/// A case as the act names it.
/// </summary>
/// <param name="CaseFileId">The case.</param>
/// <param name="Year">The year.</param>
/// <param name="Index">The index.</param>
/// <param name="Title">The title.</param>
/// <param name="RetentionKind">How the retention period was set.</param>
/// <param name="RetentionYears">The period in years.</param>
/// <param name="ScheduleReference">The article of the schedule of documents.</param>
/// <param name="RetainUntil">The last day its documents had to be kept.</param>
/// <param name="DocumentCount">How many documents it held when the act was prepared.</param>
/// <param name="RemainingCount">How many of them are left.</param>
/// <param name="IsHeld">Whether a legal hold forbids to destroy it.</param>
/// <param name="DestroyedAt">When its documents were destroyed.</param>
public sealed record DestructionActCaseDto(
    Guid CaseFileId,
    int Year,
    string Index,
    string Title,
    CaseRetentionKind RetentionKind,
    int? RetentionYears,
    string? ScheduleReference,
    DateOnly RetainUntil,
    int DocumentCount,
    int RemainingCount,
    bool IsHeld,
    DateTimeOffset? DestroyedAt);
