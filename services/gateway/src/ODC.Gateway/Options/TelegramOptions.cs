using System.ComponentModel.DataAnnotations;

namespace ODC.Gateway.Options;

/// <summary>
/// The bot in Telegram (<c>Telegram</c>).
/// </summary>
internal sealed class TelegramOptions : IValidatableObject
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "Telegram";

    /// <summary>
    /// Gets or sets the file that holds the token of the bot and nothing else. The token itself is no setting: a variable or a
    /// command line shows it to whoever lists the processes.
    /// </summary>
    [Required(ErrorMessage = "Telegram:BotTokenPath is not set.")]
    public string BotTokenPath { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the hosts a button may lead to; empty: every one.
    /// </summary>
    public string[] LinkHosts { get; set; } = [];

    /// <summary>
    /// Gets or sets how many messages are sent at once.
    /// </summary>
    [Range(1, 64)]
    public int ConcurrentMessages { get; set; } = 8;

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (LinkHosts.Any(static h => Uri.CheckHostName(h) == UriHostNameType.Unknown))
        {
            yield return new ValidationResult("Telegram:LinkHosts holds names of hosts alone, without a scheme, a port or a path.", [nameof(LinkHosts)]);
        }
    }
}
