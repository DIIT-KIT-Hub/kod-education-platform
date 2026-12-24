using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Packages.Commands.ReorderAnnexes;

/// <summary>
/// Body of <c>PUT /api/v1/documents/{id}/annexes/order</c>.
/// </summary>
/// <param name="AnnexIds">Every annex, in the new order.</param>
public sealed record AnnexOrderRequestDto([Display(Name = "Додатки")][Required][MaxLength(Document.MaxAnnexes)] IReadOnlyList<Guid> AnnexIds);
