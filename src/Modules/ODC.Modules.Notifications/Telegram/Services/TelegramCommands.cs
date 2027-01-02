using Microsoft.EntityFrameworkCore;
using ODC.Channels.Core.Telegram;
using ODC.Modules.Notifications.Telegram.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Email;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Notifications.Telegram.Services;

/// <summary>
/// Answers what people write to the bot: <c>/start</c> with a code links the chat, <c>/stop</c> takes the link back, anything
/// else gets one line of help. Only private chats count, and nothing anybody writes is kept or logged.
/// </summary>
/// <param name="master">The master database.</param>
/// <param name="links">The links.</param>
/// <param name="transport">Sends the answers.</param>
/// <param name="limiter">How often a chat is answered.</param>
internal sealed class TelegramCommands(MasterDbContext master, TelegramLinks links, ITelegramTransport transport, TelegramReplyLimiter limiter)
{
    /// <summary>
    /// The command that links a chat.
    /// </summary>
    private const string Start = "/start";

    /// <summary>
    /// The command that takes the link back.
    /// </summary>
    private const string Stop = "/stop";

    /// <summary>
    /// Carries out one update.
    /// </summary>
    /// <param name="update">The update.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task HandleAsync(TelegramUpdate update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);
        if (update.Message is not { Chat: { Type: "private" } chat } message)
        {
            return;
        }

        var words = (message.Text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var command = words.Length > 0 ? words[0] : string.Empty;
        var written = message.From?.LanguageCode?.Split('-')[0];
        if (command == Start && words.Length == 2)
        {
            var (outcome, language) = await links.LinkAsync(words[1], chat.Id, cancellationToken);
            await AnswerAsync(chat.Id, language ?? written, () => TextOf(outcome), cancellationToken);
            return;
        }

        var owner = await (from link in master.TelegramLinks.AsNoTracking()
                           join user in master.Users on link.UserId equals user.Id
                           where link.ChatId == chat.Id
                           select new { user.Id, user.Language }).FirstOrDefaultAsync(cancellationToken);
        if (command == Stop)
        {
            if (owner is not null)
            {
                await links.UnlinkAsync(owner.Id, "командою /stop у чаті з ботом", cancellationToken);
            }

            await AnswerAsync(chat.Id, owner?.Language ?? written, static () => Texts.T("Сповіщення вимкнено. Щоб знову їх отримувати, підключіть Telegram у профілі кабінету."), cancellationToken);
            return;
        }

        await AnswerAsync(chat.Id, owner?.Language ?? written, static () => Texts.T("Цей бот надсилає сповіщення кабінету. Підключити його можна у профілі кабінету, вимкнути — командою /stop."), cancellationToken);
    }

    /// <summary>
    /// The answer to a code.
    /// </summary>
    /// <param name="outcome">What became of it.</param>
    /// <returns>The text.</returns>
    private static string TextOf(TelegramLinking outcome) => outcome switch
    {
        TelegramLinking.Linked => Texts.T("Telegram підключено. Сюди надходитимуть сповіщення без назв, номерів та імен. Вимкнути їх можна командою /stop."),
        TelegramLinking.Taken => Texts.T("Цей чат уже підключено до іншого облікового запису. Спершу надішліть /stop, а тоді відкрийте посилання з профілю ще раз."),
        _ => Texts.T("Посилання вже не діє. Створіть нове у профілі кабінету."),
    };

    /// <summary>
    /// Sends an answer, unless the chat had one a moment ago.
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <param name="language">The language of the person.</param>
    /// <param name="compose">Writes the text in that language.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task AnswerAsync(long chatId, string? language, Func<string> compose, CancellationToken cancellationToken)
    {
        if (limiter.TryAnswer(chatId))
        {
            // An answer that did not get through is not sent again: the person sees nothing came and writes once more.
            _ = await transport.SendAsync(chatId, EmailLayout.InLanguage(Languages.Normalize(language), compose), null, cancellationToken);
        }
    }
}
