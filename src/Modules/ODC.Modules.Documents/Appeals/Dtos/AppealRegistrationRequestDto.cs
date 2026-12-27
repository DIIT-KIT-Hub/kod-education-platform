using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Appeals.Domain;

namespace ODC.Modules.Documents.Appeals.Dtos;

/// <summary>
/// Body of <c>POST /api/v1/appeals</c>.
/// </summary>
/// <param name="Kind">What it is.</param>
/// <param name="Way">How it came.</param>
/// <param name="ReceivedOn">The Kyiv day it was received.</param>
/// <param name="ReceivedTime">The Kyiv time an urgent request was received.</param>
/// <param name="IsSimple">Whether an appeal needs no additional study.</param>
/// <param name="IsUrgent">Whether a request for information is urgent.</param>
/// <param name="IsCollective">Whether several people signed it.</param>
/// <param name="IsRepeated">Whether the applicant turned with it before.</param>
/// <param name="IsAnonymous">Whether it names nobody: it is registered and not considered.</param>
/// <param name="ApplicantName">The full name of the applicant.</param>
/// <param name="ApplicantAddress">The address.</param>
/// <param name="ApplicantPhone">The phone number.</param>
/// <param name="ApplicantEmail">The e-mail address.</param>
/// <param name="SocialCategory">The social category they named.</param>
/// <param name="ForwardedBy">The body that sent it on.</param>
/// <param name="ForwardedNumber">The number of that body's letter.</param>
/// <param name="Subject">What it is about, without personal data.</param>
/// <param name="Summary">What it says.</param>
/// <param name="TopicId">The topic.</param>
/// <param name="RegistrationUnitId">The unit that registers it.</param>
/// <param name="ResponsibleUnitId">The unit that answers it; the one that registers it when left out.</param>
/// <param name="ExecutorId">Who carries it out, when that is known.</param>
/// <param name="IsControlled">Whether the work on it is watched.</param>
/// <param name="PreviousAppealId">An earlier appeal of the same person the user reads: the one this corrects or repeats.</param>
/// <param name="ReturnPlanned">Why it is to be returned to the applicant, when that is plain at once; of an anonymous one it says nothing.</param>
public sealed record AppealRegistrationRequestDto(
    [Display(Name = "Вид звернення")][Required] AppealKind? Kind,
    [Display(Name = "Спосіб надходження")][Required] AppealWay? Way,
    [Display(Name = "Дата надходження")][Required] DateOnly? ReceivedOn,
    TimeOnly? ReceivedTime,
    bool? IsSimple,
    bool? IsUrgent,
    bool? IsCollective,
    bool? IsRepeated,
    bool? IsAnonymous,
    [Display(Name = "ПІБ заявника")][MaxLength(Appeal.NameMaxLength)] string? ApplicantName,
    [Display(Name = "Адреса заявника")][MaxLength(Appeal.AddressMaxLength)] string? ApplicantAddress,
    [Display(Name = "Телефон заявника")][MaxLength(Appeal.PhoneMaxLength)] string? ApplicantPhone,
    [Display(Name = "Електронна пошта заявника")][MaxLength(Appeal.EmailMaxLength)] string? ApplicantEmail,
    [Display(Name = "Соціальна категорія")][MaxLength(Appeal.CategoryMaxLength)] string? SocialCategory,
    [Display(Name = "Хто переслав звернення")][MaxLength(Appeal.BodyMaxLength)] string? ForwardedBy,
    [Display(Name = "Номер супровідного листа")][MaxLength(Appeal.NumberMaxLength)] string? ForwardedNumber,
    [Display(Name = "Короткий зміст звернення")][Required][MaxLength(Appeal.SubjectMaxLength)] string Subject,
    [Display(Name = "Зміст звернення")][MaxLength(Appeal.SummaryMaxLength)] string? Summary,
    Guid? TopicId,
    [Display(Name = "Підрозділ")][Required] Guid? RegistrationUnitId,
    Guid? ResponsibleUnitId,
    Guid? ExecutorId,
    bool? IsControlled,
    Guid? PreviousAppealId = null,
    AppealReturnReason? ReturnPlanned = null)
{
    /// <summary>
    /// What the registrar wrote down, for the domain.
    /// </summary>
    /// <returns>The facts.</returns>
    internal AppealFacts ToFacts()
    {
        var day = ReceivedOn!.Value;
        var terms = new AppealTerms(
            Kind!.Value,
            day,
            ReceivedTime is { } time ? AppealDeadlines.MomentOf(day, time) : null,
            IsSimple == true,
            IsUrgent == true);
        return new AppealFacts(
            terms,
            Way!.Value,
            ForwardedBy,
            ForwardedNumber,
            IsCollective == true,
            IsRepeated == true,
            IsAnonymous == true,
            new AppealApplicant(ApplicantName, ApplicantAddress, ApplicantPhone, ApplicantEmail, SocialCategory),
            Subject,
            Summary,
            TopicId,
            PreviousAppealId);
    }
}
