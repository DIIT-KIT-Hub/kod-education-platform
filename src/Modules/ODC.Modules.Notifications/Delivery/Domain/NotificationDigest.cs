using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;

namespace ODC.Modules.Notifications.Delivery.Domain;

/// <summary>
/// Where the daily digest of an account stands (master database): which day it was done for, and which server works on it now.
/// Written by the claim of <see cref="Services.NotificationDigests"/>, so a row exists once an account's first digest was due.
/// </summary>
[AuditIgnore]
public sealed class NotificationDigest
{
    /// <summary>
    /// Initializes a new instance of the <see cref="NotificationDigest"/> class.
    /// </summary>
    /// <param name="userId">The account (a <see cref="User"/>).</param>
    public NotificationDigest(Guid userId) => UserId = userId;

    /// <summary>
    /// Gets the account.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets the last day (in Kyiv) the digest was done for, sent or not.
    /// </summary>
    public DateOnly? LastRunOn { get; private set; }

    /// <summary>
    /// Gets until when a server works on it; another one takes it over afterwards.
    /// </summary>
    public DateTimeOffset? ClaimedUntil { get; private set; }

    /// <summary>
    /// Gets up to which moment the digests told of everything: only newer notifications make another one. That is when those of
    /// the last digest sent were read, or earlier when one of them was left to a later digest.
    /// </summary>
    public DateTimeOffset? LastDigestAt { get; private set; }

    /// <summary>
    /// Finishes the digest of a day.
    /// </summary>
    /// <param name="day">The day in Kyiv.</param>
    /// <param name="toldUntil">Up to which moment the person was told of everything, or <see langword="null"/> to leave it as it
    /// was: nothing was sent, and nothing was left to a later digest.</param>
    public void Finish(DateOnly day, DateTimeOffset? toldUntil)
    {
        LastRunOn = day;
        ClaimedUntil = null;
        LastDigestAt = toldUntil ?? LastDigestAt;
    }
}
