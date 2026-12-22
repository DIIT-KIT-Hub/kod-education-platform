namespace ODC.Platform.Infrastructure.Auditing;

/// <summary>
/// The canonical content of an audit entry as its database holds it (the moment to the microsecond, the record of
/// changes as PostgreSQL writes its <c>jsonb</c> out): what a link of the chain hashes (<see cref="AuditChain.LinkHash"/>).
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="OccurredAt">The moment.</param>
/// <param name="Action">The action.</param>
/// <param name="UserId">The acting account.</param>
/// <param name="UserName">Its name then.</param>
/// <param name="EntityType">The entity's type.</param>
/// <param name="EntityId">The entity's identifier.</param>
/// <param name="Details">The details.</param>
/// <param name="IpAddress">The client's address.</param>
/// <param name="TraceId">The trace.</param>
/// <param name="UserAgent">The user agent.</param>
/// <param name="Changes">The record of changes.</param>
internal sealed record AuditRow(
    Guid Id,
    DateTimeOffset OccurredAt,
    string Action,
    Guid? UserId,
    string? UserName,
    string? EntityType,
    string? EntityId,
    string? Details,
    string? IpAddress,
    string? TraceId,
    string? UserAgent,
    string? Changes);
