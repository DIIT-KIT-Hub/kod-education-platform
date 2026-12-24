using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Notifications.Push.Domain;

/// <summary>
/// A browser a person turned the notifications on in (master database): the address its push service gave it and the keys
/// every message to it is encrypted with (RFC 8291). Whoever knows the address could send to it, so neither it nor the keys
/// are shown to anybody, the audit trail included.
/// </summary>
public sealed class PushSubscription : Entity
{
    /// <summary>
    /// The longest <see cref="Endpoint"/>.
    /// </summary>
    public const int EndpointMaxLength = 1024;

    /// <summary>
    /// The longest <see cref="P256dh"/>: 65 bytes in base64url.
    /// </summary>
    public const int P256dhMaxLength = 87;

    /// <summary>
    /// The longest <see cref="Auth"/>: 16 bytes in base64url.
    /// </summary>
    public const int AuthMaxLength = 22;

    /// <summary>
    /// The longest <see cref="Browser"/>.
    /// </summary>
    public const int BrowserMaxLength = 32;

    /// <summary>
    /// How many failures in a row remove a subscription.
    /// </summary>
    public const int MaxFailures = 20;

    /// <summary>
    /// Initializes a new instance of the <see cref="PushSubscription"/> class.
    /// </summary>
    /// <param name="userId">The account (a <see cref="User"/>).</param>
    /// <param name="endpoint">The address at the push service.</param>
    /// <param name="p256dh">The public key of the browser.</param>
    /// <param name="auth">The secret of the browser.</param>
    /// <param name="browser">The browser and its system, for the owner to recognize; empty when unknown.</param>
    /// <param name="createdAt">When.</param>
    public PushSubscription(Guid userId, string endpoint, string p256dh, string auth, string browser, DateTimeOffset createdAt)
    {
        UserId = userId;
        Endpoint = endpoint;
        P256dh = p256dh;
        Auth = auth;
        Browser = browser;
        CreatedAt = createdAt;
    }

    /// <summary>
    /// Gets the account.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets the address at the push service.
    /// </summary>
    [AuditMask]
    public string Endpoint { get; private set; }

    /// <summary>
    /// Gets the public key of the browser (an uncompressed point of P-256, base64url).
    /// </summary>
    [AuditMask]
    public string P256dh { get; private set; }

    /// <summary>
    /// Gets the secret of the browser (16 bytes, base64url).
    /// </summary>
    [AuditMask]
    public string Auth { get; private set; }

    /// <summary>
    /// Gets the browser and its system.
    /// </summary>
    public string Browser { get; private set; }

    /// <summary>
    /// Gets when the person turned the notifications on.
    /// </summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Gets when the push service took a message last.
    /// </summary>
    [AuditIgnore]
    public DateTimeOffset? LastSuccessAt { get; private set; }

    /// <summary>
    /// Gets how many messages in a row failed, at most one counted an hour (<see cref="FailedAt"/>).
    /// </summary>
    [AuditIgnore]
    public int Failures { get; private set; }

    /// <summary>
    /// Gets when a failure was counted last: a push service that is down for an hour does not cost everybody their browsers.
    /// </summary>
    [AuditIgnore]
    public DateTimeOffset? FailedAt { get; private set; }

    /// <summary>
    /// Takes the keys the same browser gives again.
    /// </summary>
    /// <param name="p256dh">The public key.</param>
    /// <param name="auth">The secret.</param>
    /// <param name="browser">The browser and its system.</param>
    public void Renew(string p256dh, string auth, string browser)
    {
        P256dh = p256dh;
        Auth = auth;
        Browser = browser;
        Failures = 0;
        FailedAt = null;
    }
}
