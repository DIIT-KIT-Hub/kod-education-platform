using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Appeals.Domain;

namespace ODC.Modules.Documents.Appeals.Queries.FindAppealDuplicates;

/// <summary>
/// Body of <c>POST /api/v1/appeals/duplicate-searches</c>.
/// </summary>
/// <param name="ApplicantName">The full name of the applicant.</param>
/// <param name="Subject">What the appeal is about.</param>
public sealed record AppealDuplicateRequestDto(
    [Display(Name = "ПІБ заявника")][Required][MaxLength(Appeal.NameMaxLength)] string ApplicantName,
    [Display(Name = "Короткий зміст звернення")][Required][MaxLength(Appeal.SubjectMaxLength)] string Subject);
