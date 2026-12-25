using ODC.Modules.Documents.Appeals.Domain;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Appeals.Dtos;

/// <summary>
/// A row of the list of appeals.
/// </summary>
/// <param name="Id">The appeal.</param>
/// <param name="Index">The registration index.</param>
/// <param name="RegisteredOn">The Kyiv day of the registration.</param>
/// <param name="Kind">What it is.</param>
/// <param name="Subject">What it is about.</param>
/// <param name="ApplicantName">Who turned, when the user may read it and it is not erased.</param>
/// <param name="IsAnonymous">Whether it names nobody.</param>
/// <param name="IsErased">Whether the personal data of the applicant was erased.</param>
/// <param name="IsApplicantHidden">Whether the applicant is not the user's to read.</param>
/// <param name="Topic">The topic.</param>
/// <param name="ResponsibleUnit">The unit that answers it.</param>
/// <param name="Executor">Who carries it out.</param>
/// <param name="DueOn">The Kyiv day of the deadline.</param>
/// <param name="DueAt">The moment of the deadline.</param>
/// <param name="IsOpen">Whether it still waits for an answer.</param>
/// <param name="IsOverdue">Whether its deadline passed without an answer.</param>
/// <param name="State">Where the work on it stands.</param>
/// <param name="Outcome">What came of it.</param>
/// <param name="IsControlled">Whether the work on it is watched.</param>
public sealed record AppealListItemDto(
    Guid Id,
    string Index,
    DateOnly RegisteredOn,
    AppealKind Kind,
    string Subject,
    string? ApplicantName,
    bool IsAnonymous,
    bool IsErased,
    bool IsApplicantHidden,
    AppealTopicOptionDto? Topic,
    UnitRefDto ResponsibleUnit,
    UserRefDto? Executor,
    DateOnly DueOn,
    DateTimeOffset DueAt,
    bool IsOpen,
    bool IsOverdue,
    AppealState State,
    AppealOutcome? Outcome,
    bool IsControlled);
