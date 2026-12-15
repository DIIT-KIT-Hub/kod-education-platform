using System.ComponentModel.DataAnnotations;
using ODC.Modules.Communication.Tickets.Domain;

namespace ODC.Modules.Communication.Tickets.Commands.CommentOnTicket;

/// <summary>
/// Multipart form of <c>POST /api/v1/tickets/{id}/messages</c>.
/// </summary>
public sealed class TicketMessageFormDto
{
    /// <summary>
    /// Gets or sets the text.
    /// </summary>
    [Display(Name = "Текст")]
    [MaxLength(TicketMessage.BodyMaxLength)]
    public string? Body { get; set; }
}
