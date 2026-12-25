using ODC.Modules.Documents.CaseFiles.Domain;

namespace ODC.Modules.Documents.CaseFiles.Dtos;

/// <summary>
/// A case in a list.
/// </summary>
/// <param name="Id">The case.</param>
/// <param name="Year">The year.</param>
/// <param name="Index">The index.</param>
/// <param name="Title">The title.</param>
/// <param name="UnitName">The unit that keeps it.</param>
/// <param name="RetentionKind">How the retention period is set.</param>
/// <param name="RetentionYears">The period in years.</param>
/// <param name="State">The state.</param>
/// <param name="DocumentCount">How many documents it holds.</param>
/// <param name="RetainUntil">The last day its documents must be kept, once it is closed.</param>
/// <param name="IsHeld">Whether a legal hold forbids to destroy it.</param>
/// <param name="IsInAct">Whether an act of destruction names it.</param>
/// <param name="CanKeep">Whether the user may change it and file documents into it.</param>
public sealed record CaseFileListItemDto(
    Guid Id,
    int Year,
    string Index,
    string Title,
    string UnitName,
    CaseRetentionKind RetentionKind,
    int? RetentionYears,
    CaseFileState State,
    int DocumentCount,
    DateOnly? RetainUntil,
    bool IsHeld,
    bool IsInAct,
    bool CanKeep);
