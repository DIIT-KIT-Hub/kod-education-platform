using ODC.Modules.Documents.CaseFiles.Domain;

namespace ODC.Modules.Documents.CaseFiles.Queries.GetDestructionAct;

/// <summary>
/// An act of destruction with what the user may do with it.
/// </summary>
/// <param name="Id">The act.</param>
/// <param name="Name">Its number, which whoever carries it out types.</param>
/// <param name="State">The state.</param>
/// <param name="Note">The note.</param>
/// <param name="PreparedByName">Who prepared it.</param>
/// <param name="PreparedAt">When it was prepared.</param>
/// <param name="ExpertName">Who approved it for the expert commission.</param>
/// <param name="ExpertApprovedAt">When the expert approved it.</param>
/// <param name="HeadName">Who approved it as the head.</param>
/// <param name="HeadApprovedAt">When the head approved it.</param>
/// <param name="ExpiresAt">Until when it may be carried out.</param>
/// <param name="EndedByName">Who refused or cancelled it.</param>
/// <param name="EndedAt">When it was refused or cancelled.</param>
/// <param name="RefusalReason">Why it was refused.</param>
/// <param name="ExecutedByName">Who confirmed the execution.</param>
/// <param name="ExecutionStartedAt">When the execution was confirmed.</param>
/// <param name="ExecutedAt">When the last document was destroyed.</param>
/// <param name="Cases">Its cases.</param>
/// <param name="CanApproveAsExpert">Whether the user may approve it for the expert commission.</param>
/// <param name="CanApproveAsHead">Whether the user may approve it as the head.</param>
/// <param name="CanCancel">Whether the user may cancel it.</param>
/// <param name="CanExecute">Whether the user may carry it out.</param>
public sealed record DestructionActDto(
    Guid Id,
    string Name,
    DestructionActState State,
    string? Note,
    string PreparedByName,
    DateTimeOffset PreparedAt,
    string? ExpertName,
    DateTimeOffset? ExpertApprovedAt,
    string? HeadName,
    DateTimeOffset? HeadApprovedAt,
    DateTimeOffset? ExpiresAt,
    string? EndedByName,
    DateTimeOffset? EndedAt,
    string? RefusalReason,
    string? ExecutedByName,
    DateTimeOffset? ExecutionStartedAt,
    DateTimeOffset? ExecutedAt,
    IReadOnlyList<DestructionActCaseDto> Cases,
    bool CanApproveAsExpert,
    bool CanApproveAsHead,
    bool CanCancel,
    bool CanExecute);
