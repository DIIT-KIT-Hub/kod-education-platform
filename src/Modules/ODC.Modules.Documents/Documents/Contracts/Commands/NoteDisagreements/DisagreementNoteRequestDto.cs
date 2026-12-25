using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Contracts.Domain;

namespace ODC.Modules.Documents.Documents.Contracts.Commands.NoteDisagreements;

/// <summary>
/// Body of <c>PUT /api/v1/documents/{id}/contract/disagreement-note</c>.
/// </summary>
/// <param name="ShownChangedAt">When the card the person was shown had been changed last (<c>changedAt</c>).</param>
/// <param name="Note">The note; none removes it.</param>
public sealed record DisagreementNoteRequestDto(
    [Display(Name = "Час зміни умов")][Required] DateTimeOffset? ShownChangedAt,
    [Display(Name = "Нотатка про розбіжності")][MaxLength(ContractTerms.DisagreementNoteMaxLength)] string? Note = null);
