using System.ComponentModel.DataAnnotations;
using ODC.Modules.Communication.Tickets.Domain;

namespace ODC.Modules.Communication.Tickets.Commands.SubmitTicket;

/// <summary>
/// Multipart form of <c>POST /api/v1/tickets</c>.
/// </summary>
public sealed class SubmitTicketFormDto
{
    /// <summary>
    /// Gets or sets what the request is about.
    /// </summary>
    [Display(Name = "Категорія")]
    [Required]
    public TicketCategory? Category { get; set; }

    /// <summary>
    /// Gets or sets how urgent it is.
    /// </summary>
    [Display(Name = "Пріоритет")]
    [Required]
    public TicketPriority? Priority { get; set; }

    /// <summary>
    /// Gets or sets the subject.
    /// </summary>
    [Display(Name = "Тема")]
    [Required]
    [MaxLength(Ticket.SubjectMaxLength)]
    public string Subject { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the description.
    /// </summary>
    [Display(Name = "Опис")]
    [Required]
    [MaxLength(TicketMessage.BodyMaxLength)]
    public string Description { get; set; } = string.Empty;
}
