using System.Globalization;
using ODC.SharedKernel.Domain;

namespace ODC.Platform.Shared.Domain.Audit;

/// <summary>
/// An immutable record of a security-relevant or business action: who (the account and its name then), what (the
/// action, the entity, the details and the record of changes), when (UTC), from where (the client's address and user
/// agent) and in which request (the trace identifier, which joins the entry to the request's log lines and spans and to
/// the <c>traceId</c> of the answer the person saw: OWASP logging cheat sheet, NIST SP 800-53 AU-3, PCI DSS 10.2.2).
/// </summary>
public sealed class AuditEntry : Entity
{
    /// <summary>
    /// The length of a trace identifier (32 hexadecimal digits, W3C Trace Context).
    /// </summary>
    public const int TraceIdLength = 32;

    /// <summary>
    /// The longest user agent kept.
    /// </summary>
    public const int MaxUserAgentLength = 512;

    /// <summary>
    /// Initializes a new instance of the <see cref="AuditEntry"/> class.
    /// </summary>
    /// <param name="occurredAt">The moment of the action.</param>
    /// <param name="action">The action code (see <see cref="AuditActions"/>).</param>
    /// <param name="userId">The acting user identifier.</param>
    /// <param name="userName">The acting user's display name at the moment of the action.</param>
    /// <param name="entityType">The affected entity type.</param>
    /// <param name="entityId">The affected entity identifier.</param>
    /// <param name="details">A short human-readable description.</param>
    /// <param name="ipAddress">The client IP address.</param>
    /// <param name="traceId">The trace identifier of the request or reaction (32 hexadecimal digits), or null.</param>
    /// <param name="userAgent">The client's user agent, or null.</param>
    public AuditEntry(
        DateTimeOffset occurredAt,
        string action,
        Guid? userId,
        string? userName,
        string? entityType,
        string? entityId,
        string? details,
        string? ipAddress,
        string? traceId = null,
        string? userAgent = null)
    {
        OccurredAt = occurredAt;
        Action = action;
        UserId = userId;
        UserName = userName;
        EntityType = entityType;
        EntityId = entityId;
        Details = Fit(Unmarked(details));
        IpAddress = ipAddress;
        TraceId = traceId is { Length: TraceIdLength } ? traceId : null;
        UserAgent = string.IsNullOrWhiteSpace(userAgent) ? null : userAgent[..Math.Min(userAgent.Length, MaxUserAgentLength)];
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AuditEntry"/> class for EF Core materialization.
    /// </summary>
    private AuditEntry()
    {
        Action = string.Empty;
    }

    /// <summary>
    /// Gets the moment of the action.
    /// </summary>
    public DateTimeOffset OccurredAt { get; private set; }

    /// <summary>
    /// Gets the action code.
    /// </summary>
    public string Action { get; private set; }

    /// <summary>
    /// Gets the acting user identifier.
    /// </summary>
    public Guid? UserId { get; private set; }

    /// <summary>
    /// Gets the acting user's display name.
    /// </summary>
    public string? UserName { get; private set; }

    /// <summary>
    /// Gets the affected entity type.
    /// </summary>
    public string? EntityType { get; private set; }

    /// <summary>
    /// Gets the affected entity identifier.
    /// </summary>
    public string? EntityId { get; private set; }

    /// <summary>
    /// Gets the human-readable description.
    /// </summary>
    public string? Details { get; private set; }

    /// <summary>
    /// Gets the client IP address.
    /// </summary>
    public string? IpAddress { get; private set; }

    /// <summary>
    /// Gets the trace identifier of the request or reaction that wrote the entry (W3C Trace Context, 32 hexadecimal
    /// digits): the key to its log lines, its spans and the <c>traceId</c> of the answer; null for an entry written
    /// outside a trace (an operator's command) or before the cabinet kept it.
    /// </summary>
    public string? TraceId { get; private set; }

    /// <summary>
    /// Gets the client's user agent (at most <see cref="MaxUserAgentLength"/> characters), or null.
    /// </summary>
    public string? UserAgent { get; private set; }

    /// <summary>
    /// Gets the record of what the action changed: every entity it added, changed or removed with the entity before and
    /// after (JSON of <see cref="ODC.Platform.Shared.Auditing.AuditChange"/>; null when it changed nothing recorded).
    /// </summary>
    public string? Changes { get; private set; }

    /// <summary>
    /// Records what the action changed (once, when the entry is written).
    /// </summary>
    /// <param name="changes">The record as JSON, or null.</param>
    public void RecordChanges(string? changes) => Changes = changes;

    /// <summary>
    /// The platform's copy of an organization's entry (the double audit): the organization's code in brackets in front of
    /// the details, the same record of changes. Only a copy begins with <c>[</c> (an entry's own details never do), so
    /// the platform's trail tells the entries about an organization by that marker.
    /// </summary>
    /// <param name="organizationCode">The organization's code.</param>
    /// <returns>The copy.</returns>
    public AuditEntry CopyFor(string organizationCode)
    {
        var copy = new AuditEntry(OccurredAt, Action, UserId, UserName, EntityType, EntityId, null, IpAddress, TraceId, UserAgent);
        copy.Details = Fit(string.Create(CultureInfo.InvariantCulture, $"[{organizationCode}] {Details}"));
        copy.RecordChanges(Changes);
        return copy;
    }

    /// <summary>
    /// Keeps the details of an entry from looking like the platform's copy of an organization's entry: a leading
    /// <c>[</c> (text a user typed, such as a name, may come first) becomes the full-width <c>［</c>.
    /// </summary>
    /// <param name="details">The details.</param>
    /// <returns>The details without a leading bracket.</returns>
    private static string? Unmarked(string? details) =>
        details is ['[', ..] ? string.Concat("［", details.AsSpan(1)) : details;

    /// <summary>
    /// Cuts the details to the 2000 characters of their column.
    /// </summary>
    /// <param name="details">The details.</param>
    /// <returns>The details, at most 2000 characters long.</returns>
    private static string? Fit(string? details) => details is { Length: > 2000 } ? details[..2000] : details;
}
