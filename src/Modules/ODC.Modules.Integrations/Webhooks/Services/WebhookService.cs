using Microsoft.EntityFrameworkCore;
using ODC.Modules.Integrations.Webhooks.Domain;
using ODC.Modules.Integrations.Webhooks.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Auditing;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Webhooks.Services;

/// <summary>
/// What the slices of the webhooks share.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="organization">The organization of the request.</param>
/// <param name="schedule">Wakes the sender.</param>
/// <param name="time">The clock.</param>
internal sealed class WebhookService(OrganizationDbContext db, IAuditLogger audit, OrganizationContext organization, WebhookSchedule schedule, TimeProvider time)
{
    /// <summary>The code of the refusal of a name another webhook has.</summary>
    public const string NameTakenCode = "webhook_name_taken";

    /// <summary>The code of the refusal to send through a webhook that is switched off.</summary>
    public const string InactiveCode = "webhook_inactive";

    /// <summary>
    /// Names a webhook for the audit trail: its name and its server, never the whole address.
    /// </summary>
    /// <param name="subscription">The webhook.</param>
    /// <returns>The text.</returns>
    public static string Describe(WebhookSubscription subscription) => $"Вебхук «{subscription.Name}», сервер {HostOf(subscription.Url)}";

    /// <summary>
    /// The host of an address.
    /// </summary>
    /// <param name="url">The address.</param>
    /// <returns>The host.</returns>
    public static string HostOf(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.IdnHost : "?";

    /// <summary>
    /// The revision of what a person sets on a webhook. Its row changes with every failed delivery, so the row's version would
    /// refuse a form nothing was changed under.
    /// </summary>
    /// <param name="subscription">The webhook.</param>
    /// <returns>The revision.</returns>
    public static string RevisionOf(WebhookSubscription subscription)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        return Revisions.OfContent(new { subscription.Name, subscription.Url, subscription.Events, subscription.IsActive });
    }

    /// <summary>
    /// The refusal to send through a webhook that is switched off.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Inactive() => Error.Conflict(Texts.T("Вебхук вимкнено. Увімкніть його та повторіть."), InactiveCode);

    /// <summary>
    /// Finds a webhook of this organization to change it.
    /// </summary>
    /// <param name="id">The webhook.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The webhook, or <see langword="null"/>.</returns>
    public Task<WebhookSubscription?> FindAsync(Guid id, CancellationToken cancellationToken)
        => db.WebhookSubscriptions.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    /// <summary>
    /// Saves a changed webhook with its audit entry. The caller wakes the sender (<see cref="Wake"/>) once the change is
    /// committed.
    /// </summary>
    /// <param name="subscription">The webhook.</param>
    /// <param name="action">The audit action.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the refusal of a taken name.</returns>
    public async Task<Result> SaveAsync(WebhookSubscription subscription, string action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        audit.Add(action, nameof(WebhookSubscription), subscription.Id.ToString(), $"{Describe(subscription)}, події: {subscription.Events}", AuditTrail.Organization);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, WebhookConfiguration.NameIndex))
        {
            return Error.Conflict(Texts.T("Вебхук із такою назвою вже є. Оберіть іншу назву."), NameTakenCode);
        }
    }

    /// <summary>
    /// Has the sender visit this organization at its next round.
    /// </summary>
    public void Wake() => schedule.Announce(organization.Require().Id, time.GetUtcNow());
}
