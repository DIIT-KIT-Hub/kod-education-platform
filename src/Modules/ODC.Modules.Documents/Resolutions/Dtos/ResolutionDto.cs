using ODC.Modules.Documents.Resolutions.Domain;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Resolutions.Dtos;

/// <summary>
/// A resolution on the card of its document.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="ParentId">The resolution it stands under, when the reader sees that one.</param>
/// <param name="Level">How deep it stands among those the reader sees (0 for the first ones).</param>
/// <param name="Author">Who wrote it.</param>
/// <param name="Text">What is asked.</param>
/// <param name="DueOn">The last day, in Kyiv time.</param>
/// <param name="DueAt">The end of that day.</param>
/// <param name="IsControlled">Whether its execution is watched.</param>
/// <param name="State">Where it stands.</param>
/// <param name="IsOverdue">Whether the last day has passed without a report of the responsible person.</param>
/// <param name="IsLate">Whether that report came after the last day.</param>
/// <param name="CreatedAt">When it was written.</param>
/// <param name="ClosedAt">When it was completed or cancelled.</param>
/// <param name="CancelReason">Why it was cancelled.</param>
/// <param name="Revision">The number of its changes: every change of the resolution names the one that was shown.</param>
/// <param name="Assignees">The people: the responsible one first.</param>
/// <param name="DueChanges">How its last day was moved, the latest first.</param>
/// <param name="CanDelegate">Whether the reader hands a part of it on.</param>
/// <param name="CanDecide">Whether the reader accepts and returns the reports.</param>
/// <param name="CanChange">Whether the reader cancels it, moves its last day, changes its people and its control.</param>
/// <param name="WorkingDays">The working days left to the last day, those it is overdue by, or those it was executed late by.</param>
/// <param name="RequiresSignature">Whether its people have it only once its author signed it.</param>
/// <param name="Signatures">The signatures of its author, the latest first.</param>
/// <param name="ControlChanges">How it was taken under control and off it, the latest first.</param>
/// <param name="CanSign">Whether the reader signs it as it is now.</param>
public sealed record ResolutionDto(
    Guid Id,
    Guid? ParentId,
    int Level,
    UserRefDto Author,
    string Text,
    DateOnly? DueOn,
    DateTimeOffset? DueAt,
    bool IsControlled,
    ResolutionState State,
    bool IsOverdue,
    bool IsLate,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ClosedAt,
    string? CancelReason,
    int Revision,
    IReadOnlyList<ResolutionAssigneeDto> Assignees,
    IReadOnlyList<ResolutionDueChangeDto> DueChanges,
    bool CanDelegate,
    bool CanDecide,
    bool CanChange,
    int? WorkingDays,
    bool RequiresSignature,
    IReadOnlyList<ResolutionSignatureDto> Signatures,
    IReadOnlyList<ResolutionControlChangeDto> ControlChanges,
    bool CanSign);
