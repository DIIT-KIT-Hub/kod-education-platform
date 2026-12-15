using System.ComponentModel.DataAnnotations;
using ODC.Modules.Communication.Chats.Domain;

namespace ODC.Modules.Communication.Chats.Commands.PostChatMessage;

/// <summary>
/// Multipart form of <c>POST /api/v1/chats/{id}/messages</c>.
/// </summary>
public sealed class SendChatMessageFormDto
{
    /// <summary>
    /// Gets or sets the identifier the browser gave the message (a resend with it lands only once).
    /// </summary>
    [Display(Name = "Ідентифікатор повідомлення")]
    [Required]
    public Guid ClientId { get; set; }

    /// <summary>
    /// Gets or sets the HTML of the editor.
    /// </summary>
    [Display(Name = "Текст")]
    [MaxLength(ChatMessage.BodyMaxLength)]
    public string? Body { get; set; }
}
