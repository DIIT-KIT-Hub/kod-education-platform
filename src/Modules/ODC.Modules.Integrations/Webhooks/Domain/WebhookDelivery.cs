using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Integrations.Webhooks.Domain;

/// <summary>
/// One event for one webhook: a row of the queue and of the log a person reads. It follows from an audited change, so it is
/// not audited itself.
/// </summary>
[AuditIgnore]
public sealed class WebhookDelivery : Entity
{
    /// <summary>How many attempts are made.</summary>
    public const int MaxAttempts = 10;

    /// <summary>The longest name of an event.</summary>
    public const int EventTypeMaxLength = 64;

    /// <summary>The pause after the first failure; every next one is twice as long.</summary>
    public static readonly TimeSpan FirstPause = TimeSpan.FromMinutes(1);

    /// <summary>The longest pause.</summary>
    public static readonly TimeSpan LongestPause = TimeSpan.FromHours(6);

    /// <summary>
    /// Initializes a new instance of the <see cref="WebhookDelivery"/> class.
    /// </summary>
    /// <param name="id">The identifier, which the other system sees (<c>ODC-Delivery</c>).</param>
    /// <param name="subscriptionId">The webhook.</param>
    /// <param name="eventId">The event inside the cabinet: the same one is delivered to a webhook once.</param>
    /// <param name="eventType">The public name of the event.</param>
    /// <param name="payload">The body, JSON.</param>
    /// <param name="now">The current moment.</param>
    public WebhookDelivery(Guid id, Guid subscriptionId, Guid eventId, string eventType, string payload, DateTimeOffset now)
    {
        Id = id;
        SubscriptionId = subscriptionId;
        EventId = eventId;
        EventType = eventType;
        Payload = payload;
        CreatedAt = now;
        NextAttemptAt = now;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="WebhookDelivery"/> class for EF Core.
    /// </summary>
    private WebhookDelivery()
    {
    }

    /// <summary>Gets the webhook.</summary>
    public Guid SubscriptionId { get; private set; }

    /// <summary>Gets the event inside the cabinet.</summary>
    public Guid EventId { get; private set; }

    /// <summary>Gets the public name of the event.</summary>
    public string EventType { get; private set; } = string.Empty;

    /// <summary>Gets the body.</summary>
    public string Payload { get; private set; } = string.Empty;

    /// <summary>Gets where it stands.</summary>
    public WebhookDeliveryStatus Status { get; private set; }

    /// <summary>Gets how many attempts were made.</summary>
    public int Attempts { get; private set; }

    /// <summary>Gets when the next attempt is due (a claimed one: when its lease ends).</summary>
    public DateTimeOffset NextAttemptAt { get; private set; }

    /// <summary>Gets when the last attempt ended.</summary>
    public DateTimeOffset? LastAttemptAt { get; private set; }

    /// <summary>Gets the status the server answered last.</summary>
    public int? LastStatusCode { get; private set; }

    /// <summary>Gets why the last attempt failed.</summary>
    public WebhookFailure? LastFailure { get; private set; }

    /// <summary>Gets when it was put into the queue.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Gets when it was delivered or given up.</summary>
    public DateTimeOffset? FinishedAt { get; private set; }

    /// <summary>
    /// The pause after a number of failed attempts.
    /// </summary>
    /// <param name="attempts">The attempts made.</param>
    /// <returns>The pause.</returns>
    public static TimeSpan PauseAfter(int attempts)
    {
        var pause = FirstPause * Math.Pow(2, Math.Clamp(attempts - 1, 0, 30));
        return pause < LongestPause ? pause : LongestPause;
    }

    /// <summary>
    /// Records that the server took it.
    /// </summary>
    /// <param name="statusCode">The status.</param>
    /// <param name="now">The current moment.</param>
    public void Succeeded(int statusCode, DateTimeOffset now)
    {
        Attempts++;
        LastAttemptAt = now;
        LastStatusCode = statusCode;
        LastFailure = null;
        Status = WebhookDeliveryStatus.Delivered;
        FinishedAt = now;
    }

    /// <summary>
    /// Records a failed attempt: the next one comes after a growing pause, and after the last one it is given up.
    /// </summary>
    /// <param name="failure">Why.</param>
    /// <param name="statusCode">The status, if the server answered.</param>
    /// <param name="now">The current moment.</param>
    public void Failed(WebhookFailure failure, int? statusCode, DateTimeOffset now)
    {
        Attempts++;
        LastAttemptAt = now;
        LastStatusCode = statusCode;
        LastFailure = failure;
        if (Attempts >= MaxAttempts)
        {
            Status = WebhookDeliveryStatus.Dead;
            FinishedAt = now;
            return;
        }

        NextAttemptAt = now + PauseAfter(Attempts);
    }

    /// <summary>
    /// Puts it into the queue again with every attempt ahead of it.
    /// </summary>
    /// <param name="now">The current moment.</param>
    public void Requeue(DateTimeOffset now)
    {
        Status = WebhookDeliveryStatus.Pending;
        Attempts = 0;
        NextAttemptAt = now;
        FinishedAt = null;
    }
}
