using ODC.Modules.Documents.Resolutions.Domain;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Resolutions.Dtos;

/// <summary>
/// A resolution in a list.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="DocumentId">Its document.</param>
/// <param name="RegistrationNumber">The document's registration number.</param>
/// <param name="DocumentTitle">The document's title.</param>
/// <param name="Text">What is asked.</param>
/// <param name="Author">Who wrote it.</param>
/// <param name="Responsible">Who answers for it.</param>
/// <param name="State">Where it stands.</param>
/// <param name="HasReports">Whether a report waits for the author.</param>
/// <param name="IsControlled">Whether its execution is watched.</param>
/// <param name="DueOn">The last day, in Kyiv time.</param>
/// <param name="DueAt">The end of that day.</param>
/// <param name="IsOverdue">Whether the last day has passed without a report of the responsible person.</param>
/// <param name="IsLate">Whether that report came after the last day.</param>
/// <param name="ExecutedOn">The day of that report.</param>
/// <param name="CreatedAt">When it was written.</param>
/// <param name="WorkingDays">The working days left to the last day, those it is overdue by, or those it was executed late by.</param>
/// <param name="IsSigned">Whether its author signed it.</param>
/// <param name="IsChangedAfterSigning">Whether it was changed after that and not signed again.</param>
public sealed record ResolutionListItemDto(
    Guid Id,
    Guid DocumentId,
    string? RegistrationNumber,
    string DocumentTitle,
    string Text,
    UserRefDto Author,
    UserRefDto Responsible,
    ResolutionState State,
    bool HasReports,
    bool IsControlled,
    DateOnly? DueOn,
    DateTimeOffset? DueAt,
    bool IsOverdue,
    bool IsLate,
    DateOnly? ExecutedOn,
    DateTimeOffset CreatedAt,
    int? WorkingDays,
    bool IsSigned,
    bool IsChangedAfterSigning);
