using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Deals.Domain;

namespace ODC.Modules.Documents.Deals.Commands.DeclineDealRoomOffer;

/// <summary>
/// Body of <c>POST /api/v1/deal-rooms/{id}/offers/{offerId}/refusal</c>.
/// </summary>
/// <param name="Reason">Why the file is declined.</param>
public sealed record DeclineDealRoomOfferRequestDto([Display(Name = "Причина")][Required][MaxLength(DealRoomOffer.ReasonMaxLength)] string Reason);
