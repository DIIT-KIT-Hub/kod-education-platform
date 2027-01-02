using System.ComponentModel.DataAnnotations;
using System.Globalization;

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
    /// Turns a name into its ASCII form as browsers do.
    /// </summary>
    private static readonly IdnMapping Mapping = new();

    /// <summary>
    /// Gets or sets the file that holds the token of the bot and nothing else. The token itself is no setting: a variable or a
    /// command line shows it to whoever lists the processes.
    /// </summary>
    [Required(ErrorMessage = "Telegram:BotTokenPath is not set.")]
    public string BotTokenPath { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the hosts a button may lead to; empty: every one. A name of another script is written as people read it
    /// (<c>кабінет.укр</c>) or in its ASCII form (<c>xn--…</c>).
    /// </summary>
    public string[] LinkHosts { get; set; } = [];

    /// <summary>
    /// Gets or sets how many messages are sent at once.
    /// </summary>
    [Range(1, 64)]
    public int ConcurrentMessages { get; set; } = 8;

    /// <summary>
    /// The hosts a button may lead to, each in the form the address of a button has it: lower case and ASCII, a name of another
    /// script in its <c>xn--</c> form. An address is compared with these, never with the setting as it was typed.
    /// </summary>
    /// <returns>The hosts.</returns>
    public string[] GetLinkHostNames() => [.. LinkHosts.Select(static h => AsciiOf(h) ?? h)];

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (LinkHosts.Any(static h => Uri.CheckHostName(h) == UriHostNameType.Unknown || AsciiOf(h) is null))
        {
            yield return new ValidationResult("Telegram:LinkHosts holds names of hosts alone, without a scheme, a port or a path.", [nameof(LinkHosts)]);
        }
    }

    /// <summary>
    /// A host as the address of a button names it.
    /// </summary>
    /// <param name="host">The host as the setting has it.</param>
    /// <returns>The host in lower case and ASCII, or <see langword="null"/> when it has no such form.</returns>
    private static string? AsciiOf(string host)
    {
        if (Uri.CheckHostName(host) != UriHostNameType.Dns)
        {
            // An address of a machine is written one way.
            return host.ToLowerInvariant();
        }

        try
        {
            return Mapping.GetAscii(host).ToLowerInvariant();
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
