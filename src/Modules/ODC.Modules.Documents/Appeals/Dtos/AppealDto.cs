using ODC.Modules.Documents.Appeals.Domain;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Appeals.Dtos;

/// <summary>
/// The card of an appeal.
/// </summary>
/// <param name="Id">The appeal.</param>
/// <param name="Index">The registration index.</param>
/// <param name="RegisteredOn">The Kyiv day of the registration.</param>
/// <param name="RegisteredBy">Who registered it.</param>
/// <param name="Kind">What it is.</param>
/// <param name="Way">How it came.</param>
/// <param name="ForwardedBy">The body that sent it on to the organization.</param>
/// <param name="ForwardedNumber">The number of that body's letter.</param>
/// <param name="ReceivedOn">The Kyiv day it was received.</param>
/// <param name="ReceivedAt">The moment an urgent request was received.</param>
/// <param name="IsCollective">Whether several people signed it.</param>
/// <param name="IsRepeated">Whether the applicant turned with it before.</param>
/// <param name="IsAnonymous">Whether it names nobody.</param>
/// <param name="IsSimple">Whether it needs no additional study.</param>
/// <param name="IsUrgent">Whether it is an urgent request.</param>
/// <param name="IsControlled">Whether the work on it is watched.</param>
/// <param name="Subject">What it is about.</param>
/// <param name="Topic">The topic.</param>
/// <param name="RegistrationUnit">The unit that registered it.</param>
/// <param name="ResponsibleUnit">The unit that answers it.</param>
/// <param name="Executor">Who carries it out.</param>
/// <param name="Applicant">Who turned, when the user may read it, it is not anonymous and not erased.</param>
/// <param name="Summary">What it says, when the user may read it.</param>
/// <param name="IsApplicantHidden">Whether the applicant and what was written about them are not the user's to read.</param>
/// <param name="State">Where the work on it stands.</param>
/// <param name="Outcome">What came of it.</param>
/// <param name="DueOn">The Kyiv day of the deadline.</param>
/// <param name="DueAt">The moment of the deadline.</param>
/// <param name="IsOverdue">Whether the deadline passed without an answer.</param>
/// <param name="InformedOn">The day the applicant was told that the deadline is extended.</param>
/// <param name="RedirectedTo">The body it was sent on to.</param>
/// <param name="RedirectedOn">The day it was sent on.</param>
/// <param name="AnsweredOn">The Kyiv day of the answer.</param>
/// <param name="IsInTime">Whether it was answered or sent on in time; nothing until it is.</param>
/// <param name="ClosedAt">When nothing more was to be done.</param>
/// <param name="ErasedAt">When the personal data of the applicant was erased.</param>
/// <param name="Answer">The document that answers it.</param>
/// <param name="Files">The received documents.</param>
/// <param name="Timeline">What was done, in its order.</param>
/// <param name="Revision">The revision a change names.</param>
/// <param name="Rights">What the user may do now.</param>
public sealed record AppealDto(
    Guid Id,
    string Index,
    DateOnly RegisteredOn,
    UserRefDto RegisteredBy,
    AppealKind Kind,
    AppealWay Way,
    string? ForwardedBy,
    string? ForwardedNumber,
    DateOnly ReceivedOn,
    DateTimeOffset? ReceivedAt,
    bool IsCollective,
    bool IsRepeated,
    bool IsAnonymous,
    bool IsSimple,
    bool IsUrgent,
    bool IsControlled,
    string Subject,
    AppealTopicOptionDto? Topic,
    UnitRefDto RegistrationUnit,
    UnitRefDto ResponsibleUnit,
    UserRefDto? Executor,
    AppealApplicantDto? Applicant,
    string? Summary,
    bool IsApplicantHidden,
    AppealState State,
    AppealOutcome? Outcome,
    DateOnly DueOn,
    DateTimeOffset DueAt,
    bool IsOverdue,
    DateOnly? InformedOn,
    string? RedirectedTo,
    DateOnly? RedirectedOn,
    DateOnly? AnsweredOn,
    bool? IsInTime,
    DateTimeOffset? ClosedAt,
    DateTimeOffset? ErasedAt,
    AppealDocumentDto? Answer,
    IReadOnlyList<AppealDocumentDto> Files,
    IReadOnlyList<AppealActionDto> Timeline,
    int Revision,
    AppealRightsDto Rights);
