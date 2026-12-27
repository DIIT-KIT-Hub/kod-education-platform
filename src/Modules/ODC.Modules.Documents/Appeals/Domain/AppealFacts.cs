namespace ODC.Modules.Documents.Appeals.Domain;

/// <summary>
/// What the registrar writes down of an appeal.
/// </summary>
/// <param name="Terms">What its deadline is counted from.</param>
/// <param name="Way">How it came.</param>
/// <param name="ForwardedBy">The body that sent it on.</param>
/// <param name="ForwardedNumber">The number of that body's letter.</param>
/// <param name="IsCollective">Whether several people signed it.</param>
/// <param name="IsRepeated">Whether the applicant turned with it before.</param>
/// <param name="IsAnonymous">Whether it names nobody.</param>
/// <param name="Applicant">Who turned.</param>
/// <param name="Subject">What it is about, without personal data.</param>
/// <param name="Summary">What it says.</param>
/// <param name="TopicId">The topic.</param>
/// <param name="PreviousAppealId">An earlier appeal of the same person: the one this corrects or repeats.</param>
public sealed record AppealFacts(
    AppealTerms Terms,
    AppealWay Way,
    string? ForwardedBy,
    string? ForwardedNumber,
    bool IsCollective,
    bool IsRepeated,
    bool IsAnonymous,
    AppealApplicant Applicant,
    string Subject,
    string? Summary,
    Guid? TopicId,
    Guid? PreviousAppealId = null);
