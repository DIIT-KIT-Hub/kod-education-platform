using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Integrations.Webhooks.Domain;

/// <summary>
/// A webhook of an organization: the address of another system the cabinet tells of the chosen events. It belongs to the
/// organization, so it stays when the person who set it up leaves.
/// </summary>
public sealed class WebhookSubscription : AuditableEntity
{
    /// <summary>The longest name.</summary>
    public const int NameMaxLength = 64;

    /// <summary>The longest list of events (their names with spaces between them).</summary>
    public const int EventsMaxLength = 512;

    /// <summary>The longest protected secret.</summary>
    public const int SecretMaxLength = 1024;

    /// <summary>
    /// Initializes a new instance of the <see cref="WebhookSubscription"/> class.
    /// </summary>
    /// <param name="createdById">Who sets it up.</param>
    public WebhookSubscription(Guid createdById) => CreatedById = createdById;

    /// <summary>
    /// Initializes a new instance of the <see cref="WebhookSubscription"/> class for EF Core.
    /// </summary>
    private WebhookSubscription()
    {
    }

    /// <summary>Gets the name.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the address; its path may hold a token of the other system, so the audit trail does not repeat it.</summary>
    [AuditMask]
    public string Url { get; private set; } = string.Empty;

    /// <summary>Gets the signing secret, encrypted with Data Protection.</summary>
    [AuditMask]
    public string Secret { get; private set; } = string.Empty;

    /// <summary>Gets the names of the events, with spaces between them.</summary>
    public string Events { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether events are delivered.</summary>
    public bool IsActive { get; private set; } = true;

    /// <summary>Gets who set it up.</summary>
    public Guid CreatedById { get; private set; }

    /// <summary>Gets how many attempts failed in a row.</summary>
    [AuditIgnore]
    public int ConsecutiveFailures { get; private set; }

    /// <summary>Gets when the cabinet switched it off by itself.</summary>
    public DateTimeOffset? DisabledAt { get; private set; }

    /// <summary>Gets why the cabinet switched it off.</summary>
    public WebhookDisabling? DisabledReason { get; private set; }

    /// <summary>
    /// Lists the events it tells of.
    /// </summary>
    /// <returns>The names.</returns>
    public IReadOnlyList<string> ListEvents() => Events.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// Changes what a person sets. Switching it on again forgets the failures it was switched off for.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="url">The address (<see cref="WebhookAddress.Normalize"/>).</param>
    /// <param name="events">The names of the events.</param>
    /// <param name="isActive">Whether events are delivered.</param>
    /// <exception cref="DomainException">No event is chosen, or an unknown one.</exception>
    public void Set(string name, string url, IReadOnlyCollection<string> events, bool isActive)
    {
        ArgumentNullException.ThrowIfNull(events);
        if (events.Count == 0 || events.Any(static e => !WebhookEvents.All.Contains(e, StringComparer.Ordinal)))
        {
            throw new DomainException(Texts.T("Оберіть хоча б одну подію з переліку."));
        }

        Name = Guard.Text(name, NameMaxLength, "Назва вебхука");
        Url = url;
        Events = string.Join(' ', WebhookEvents.All.Where(e => events.Contains(e, StringComparer.Ordinal)));
        IsActive = isActive;
        if (isActive)
        {
            ConsecutiveFailures = 0;
            DisabledAt = null;
            DisabledReason = null;
        }
    }

    /// <summary>
    /// Gives it a signing secret.
    /// </summary>
    /// <param name="protectedSecret">The secret, encrypted.</param>
    public void SetSecret(string protectedSecret) => Secret = protectedSecret;

    /// <summary>
    /// Records a delivery the server took.
    /// </summary>
    public void Succeeded() => ConsecutiveFailures = 0;

    /// <summary>
    /// Records a failed attempt; too many in a row, or an address that is gone, switch the webhook off.
    /// </summary>
    /// <param name="gone">Whether the server answered that the address is gone (410).</param>
    /// <param name="disableAfter">How many failures in a row switch it off.</param>
    /// <param name="now">The current moment.</param>
    /// <returns><see langword="true"/> when this failure switched it off.</returns>
    public bool Failed(bool gone, int disableAfter, DateTimeOffset now)
    {
        ConsecutiveFailures++;
        if (!IsActive || (!gone && ConsecutiveFailures < disableAfter))
        {
            return false;
        }

        IsActive = false;
        DisabledAt = now;
        DisabledReason = gone ? WebhookDisabling.Gone : WebhookDisabling.TooManyFailures;
        return true;
    }
}
