using ODC.Channels.Core.Telegram;

namespace ODC.Channels.Core.Protocol;

/// <summary>
/// What is passed on of something a person wrote to the bot: these five values and nothing else Telegram tells.
/// </summary>
/// <param name="UpdateId">The number of the update. It stands alone when the rest could not be read.</param>
/// <param name="ChatId">The chat.</param>
/// <param name="ChatType">The kind of the chat.</param>
/// <param name="LanguageCode">The language of the person's Telegram.</param>
/// <param name="Text">The text, at most <see cref="GatewayLimits.MaxCommandText"/> characters.</param>
public sealed record GatewayUpdate(long UpdateId, long? ChatId = null, string? ChatType = null, string? LanguageCode = null, string? Text = null)
{
    /// <summary>
    /// Reduces an update of Telegram to what is passed on.
    /// </summary>
    /// <param name="update">The update.</param>
    /// <returns>The five values.</returns>
    public static GatewayUpdate Of(TelegramUpdate update)
    {
        ArgumentNullException.ThrowIfNull(update);
        return update.Message is { Chat: { } chat } message
            ? new GatewayUpdate(update.UpdateId, chat.Id, NameOf(chat.Type), NameOf(message.From?.LanguageCode), Cut(message.Text))
            : new GatewayUpdate(update.UpdateId);
    }

    /// <summary>
    /// Gives the update in the form the commands are read in.
    /// </summary>
    /// <returns>The update.</returns>
    public TelegramUpdate ToUpdate()
        => new(UpdateId, ChatId is { } chat ? new TelegramMessage(new TelegramChat(chat, ChatType), new TelegramSender(LanguageCode), Cut(Text)) : null);

    /// <summary>
    /// Passes on a kind or a code only when it is as short as they are.
    /// </summary>
    /// <param name="name">The value.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    private static string? NameOf(string? name) => name?.Length <= GatewayLimits.MaxName ? name : null;

    /// <summary>
    /// Cuts a text, never through the middle of a character of two parts.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>Its beginning.</returns>
    private static string? Cut(string? text)
    {
        if (text is null || text.Length <= GatewayLimits.MaxCommandText)
        {
            return text;
        }

        var length = char.IsHighSurrogate(text[GatewayLimits.MaxCommandText - 1]) ? GatewayLimits.MaxCommandText - 1 : GatewayLimits.MaxCommandText;
        return text[..length];
    }
}
