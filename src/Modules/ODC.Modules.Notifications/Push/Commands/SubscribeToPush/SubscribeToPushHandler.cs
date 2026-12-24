using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Notifications.Push.Domain;
using ODC.Modules.Notifications.Push.Options;
using ODC.Modules.Notifications.Push.Persistence;
using ODC.Modules.Notifications.Push.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Push.Commands.SubscribeToPush;

/// <summary>
/// Checks the subscription and keeps it. A browser belongs to whoever turned the notifications on in it last: on a shared
/// computer the account before gets nothing there any more.
/// </summary>
/// <param name="master">The master database.</param>
/// <param name="currentUser">The person.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="options">The allowed push services.</param>
/// <param name="time">The clock.</param>
internal sealed class SubscribeToPushHandler(MasterDbContext master, ICurrentUser currentUser, IAuditLogger audit, IOptions<PushOptions> options, TimeProvider time)
    : IRequestHandler<SubscribeToPushCommand, Result>
{
    /// <summary>
    /// How many browsers one person may have.
    /// </summary>
    internal const int MaxPerPerson = 10;

    /// <inheritdoc />
    public async Task<Result> HandleAsync(SubscribeToPushCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        if (!options.Value.IsEnabled)
        {
            return PushErrors.Unavailable();
        }

        var wanted = request.Subscription;
        if (PushAddress.Find(wanted.Endpoint, options.Value.ListHosts()) is null)
        {
            return PushErrors.UnknownService();
        }

        if (PushKeys.Find(wanted.P256dh, wanted.Auth) is not { } keys)
        {
            return PushErrors.InvalidKeys();
        }

        var subscription = new PushSubscription(me, wanted.Endpoint, keys.P256dh, keys.Auth, BrowserNames.Of(currentUser.UserAgent), time.GetUtcNow());
        return await DomainErrors.RunGuardedAsync(() => ModelRules.InTransactionAsync(master, ct => SaveAsync(subscription, ct), cancellationToken));
    }

    /// <summary>
    /// Saves the subscription; the lock keeps the count of the person's browsers as it was read until the commit.
    /// </summary>
    /// <param name="wanted">The subscription, checked.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    private async Task<Result> SaveAsync(PushSubscription wanted, CancellationToken cancellationToken)
    {
        // The transaction may run again after a broken connection: nothing of the attempt before it stays.
        audit.Discard();
        master.DiscardChanges();
        var key = $"odc.push-subscriptions:{wanted.UserId:N}";
        await master.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);

        var known = await master.PushSubscriptions.FirstOrDefaultAsync(s => s.Endpoint == wanted.Endpoint, cancellationToken);
        if (known?.UserId == wanted.UserId)
        {
            known.Renew(wanted.P256dh, wanted.Auth, wanted.Browser);
            Note(AuditActions.PushSubscribed, known, "Поновлено сповіщення у браузері");
            await master.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }

        if (await master.PushSubscriptions.CountAsync(s => s.UserId == wanted.UserId, cancellationToken) >= MaxPerPerson)
        {
            return PushErrors.TooMany(MaxPerPerson);
        }

        if (known is not null)
        {
            // Saved first: two rows with one address would not stand together.
            master.PushSubscriptions.Remove(known);
            Note(AuditActions.PushUnsubscribed, known, "Сповіщення в цьому браузері увімкнув інший обліковий запис");
            await master.SaveChangesAsync(cancellationToken);
        }

        master.PushSubscriptions.Add(wanted);
        Note(AuditActions.PushSubscribed, wanted, "Увімкнено сповіщення у браузері");
        await master.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    /// <summary>
    /// Adds an audit entry about a browser.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <param name="subscription">The browser.</param>
    /// <param name="what">What happened.</param>
    private void Note(string action, PushSubscription subscription, string what)
        => audit.Add(action, nameof(PushSubscription), subscription.Id.ToString(), $"{what}: {subscription.Browser}", AuditTrail.Platform);
}
