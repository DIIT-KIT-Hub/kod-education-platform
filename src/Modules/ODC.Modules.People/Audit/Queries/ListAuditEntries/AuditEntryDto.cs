namespace ODC.Modules.People.Audit.Queries.ListAuditEntries;

/// <summary>
/// A row of the audit trail.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="OccurredAt">The moment of the action.</param>
/// <param name="Action">The action code.</param>
/// <param name="UserId">The acting user identifier.</param>
/// <param name="UserName">The acting user's name at the moment of the action.</param>
/// <param name="EntityType">The affected entity type.</param>
/// <param name="EntityId">The affected entity identifier.</param>
/// <param name="Details">The description.</param>
/// <param name="IpAddress">The client IP address.</param>
/// <param name="Person">The acting user as they are now: the photo and where they work (none for an account that is gone,
/// the system or a request nobody signed in for).</param>
/// <param name="OrganizationCode">The organization whose trail holds the entry, or <see langword="null"/> for the
/// platform's trail (accounts, catalogs, requests to the support).</param>
/// <param name="Changes">What the action changed: each entity before and after (empty for an entry without a record).</param>
/// <param name="TraceId">The trace identifier of the request that wrote the entry (32 hexadecimal digits: the
/// <c>traceId</c> of its answer and the key of its log lines), or null.</param>
/// <param name="UserAgent">The client's user agent, or null.</param>
public sealed record AuditEntryDto(
    Guid Id,
    DateTimeOffset OccurredAt,
    string Action,
    Guid? UserId,
    string? UserName,
    string? EntityType,
    string? EntityId,
    string? Details,
    string? IpAddress,
    AuditPersonDto? Person,
    string? OrganizationCode,
    IReadOnlyList<AuditChangeDto> Changes,
    string? TraceId,
    string? UserAgent);
