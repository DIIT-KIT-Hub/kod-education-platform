using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Registration.Dtos;

namespace ODC.Modules.Documents.Registration.Commands.RegisterDocument;

/// <summary>
/// Body of <c>POST /api/v1/documents/{id}/registration</c>.
/// </summary>
/// <param name="JournalId">The journal.</param>
/// <param name="Facts">What the registrar writes of the document (none: nothing).</param>
/// <param name="AnswersDocumentId">The incoming document an outgoing one answers.</param>
public sealed record RegisterDocumentRequestDto(
    [Display(Name = "Журнал реєстрації")][Required] Guid? JournalId,
    RegistrationFactsRequestDto? Facts = null,
    Guid? AnswersDocumentId = null);
