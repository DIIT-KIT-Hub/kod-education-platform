using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Registration.Domain;

namespace ODC.Modules.Documents.Registration.Queries.CheckIncomingDuplicate;

/// <summary>
/// Body of <c>POST /api/v1/incoming-documents/duplicate-checks</c>: a name never travels in an address.
/// </summary>
/// <param name="CorrespondentNumber">The number the correspondent gave the document.</param>
/// <param name="CorrespondentDate">The date the correspondent gave it.</param>
/// <param name="CorrespondentId">The correspondent in the directory.</param>
/// <param name="CorrespondentName">The name of one outside the directory.</param>
public sealed record IncomingDuplicateRequestDto(
    [Display(Name = "Номер кореспондента")][Required][MaxLength(DocumentRegistration.CorrespondentNumberMaxLength)] string CorrespondentNumber,
    [Display(Name = "Дата кореспондента")][Required] DateOnly? CorrespondentDate,
    Guid? CorrespondentId = null,
    [Display(Name = "Кореспондент")][MaxLength(DocumentRegistration.CorrespondentNameMaxLength)] string? CorrespondentName = null);
