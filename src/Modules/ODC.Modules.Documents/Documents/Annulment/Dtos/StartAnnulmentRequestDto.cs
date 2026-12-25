using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Annulment.Dtos;

/// <summary>
/// Body of <c>POST /api/v1/documents/{id}/annulment</c>.
/// </summary>
/// <param name="Reason">Why the document is annulled; the act says so to its parties.</param>
public sealed record StartAnnulmentRequestDto([Display(Name = "Причина анулювання")][Required][MaxLength(Document.AnnulmentGroundsMaxLength)] string Reason);
