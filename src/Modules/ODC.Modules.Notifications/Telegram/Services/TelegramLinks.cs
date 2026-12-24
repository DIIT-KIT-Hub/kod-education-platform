using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Notifications.Telegram.Domain;
using ODC.Modules.Notifications.Telegram.Persistence;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Email;

namespace ODC.Modules.Notifications.Telegram.Services;

/// <summary>
/// Links chats to accounts and takes the links back, each with its audit entry in the same save.
/// </summary>
/// <param name="master">The master database.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="outbox">The e-mail queue: the owner is told of a new link.</param>
/// <param name="email">The address of the cabinet.</param>
/// <param name="time">The clock.</param>
internal sealed class TelegramLinks(MasterDbContext master, IAuditLogger audit, IEmailOutbox outbox, IOptions<EmailOptions> email, TimeProvider time)
{
    /// <summary>
    /// Links the chat that sent a code to the account the code was made for; the code works once.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="chatId">The chat.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome and the language of the account once it is linked.</returns>
    public async Task<(TelegramLinking Outcome, string? Language)> LinkAsync(string code, long chatId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(code);
        if (!TelegramCodes.IsCode(code))
        {
            return (TelegramLinking.Refused, null);
        }

        var hash = TelegramCodes.HashOf(code);
        try
        {
            return await ModelRules.InTransactionAsync(master, ct => LinkOnceAsync(hash, chatId, ct), cancellationToken);
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsRace(exception))
        {
            // The same code or chat was used at the same moment elsewhere: one of the two links it.
            Forget();
            return (TelegramLinking.Refused, null);
        }
    }

    /// <summary>
    /// Takes the link of an account back.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="reason">Who or what ended it, for the audit trail.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether there was one.</returns>
    public async Task<bool> UnlinkAsync(Guid userId, string reason, CancellationToken cancellationToken)
    {
        if (await master.TelegramLinks.FirstOrDefaultAsync(l => l.UserId == userId, cancellationToken) is not { } link)
        {
            return false;
        }

        master.TelegramLinks.Remove(link);
        audit.Add(AuditActions.TelegramUnlinked, nameof(TelegramLink), userId.ToString(), $"Відключено Telegram: {reason}", AuditTrail.Platform);
        try
        {
            await master.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Taken back elsewhere at the same moment.
            Forget();
            return false;
        }
    }

    /// <summary>
    /// Checks the code and saves the link inside the transaction (run again as a whole after a broken connection).
    /// </summary>
    /// <param name="hash">The hash of the code.</param>
    /// <param name="chatId">The chat.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome and the language of the account.</returns>
    private async Task<(TelegramLinking Outcome, string? Language)> LinkOnceAsync(string hash, long chatId, CancellationToken cancellationToken)
    {
        Forget();
        var now = time.GetUtcNow();
        if (await master.TelegramLinkCodes.FirstOrDefaultAsync(c => c.CodeHash == hash, cancellationToken) is not { } code)
        {
            return (TelegramLinking.Refused, null);
        }

        var user = await master.Users.AsNoTracking().SingleAsync(u => u.Id == code.UserId, cancellationToken);
        if (await master.TelegramLinks.AnyAsync(l => l.ChatId == chatId && l.UserId != user.Id, cancellationToken))
        {
            // The code stays for another chat, until its time runs out.
            return (TelegramLinking.Taken, null);
        }

        master.TelegramLinkCodes.Remove(code);
        if (code.ExpiresAt <= now || !user.IsActive || code.StampFingerprint != JwtTokenService.StampFingerprint(user.SecurityStamp))
        {
            await master.SaveChangesAsync(cancellationToken);
            return (TelegramLinking.Refused, null);
        }

        if (await master.TelegramLinks.FirstOrDefaultAsync(l => l.UserId == user.Id, cancellationToken) is { } link)
        {
            link.MoveTo(chatId, now);
        }
        else
        {
            master.TelegramLinks.Add(new TelegramLink(user.Id, chatId, now));
        }

        audit.AddFor(AuditActions.TelegramLinked, user.Id, user.FullName, "Підключено Telegram для сповіщень");
        if (outbox.IsEnabled && !string.IsNullOrEmpty(user.Email))
        {
            outbox.Enqueue(TelegramEmails.Linked(user, email.Value.SiteUrl));
        }

        await master.SaveChangesAsync(cancellationToken);
        return (TelegramLinking.Linked, user.Language);
    }

    /// <summary>
    /// Drops what an attempt before left unsaved.
    /// </summary>
    private void Forget()
    {
        audit.Discard();
        outbox.Discard();
        master.DiscardChanges();
    }
}
