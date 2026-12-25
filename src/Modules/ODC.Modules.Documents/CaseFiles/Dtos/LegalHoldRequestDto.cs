using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.CaseFiles.Domain;

namespace ODC.Modules.Documents.CaseFiles.Dtos;

/// <summary>
/// Body of a request that forbids to destroy a case or a document.
/// </summary>
/// <param name="Reason">The reason.</param>
public sealed record LegalHoldRequestDto(
    [Display(Name = "Причина")][Required][MaxLength(LegalHold.ReasonMaxLength)] string Reason);
