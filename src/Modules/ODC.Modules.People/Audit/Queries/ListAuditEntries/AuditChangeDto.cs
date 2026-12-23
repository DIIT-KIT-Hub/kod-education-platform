using ODC.Platform.Shared.Auditing;

namespace ODC.Modules.People.Audit.Queries.ListAuditEntries;

/// <summary>
/// One entity an audited action added, changed or removed, with the entity before and after.
/// </summary>
/// <param name="Entity">The entity (its class; "Owner.Class" for an owned one).</param>
/// <param name="Key">The key values, joined by "/".</param>
/// <param name="State">What happened to it, or that the record was cut here.</param>
/// <param name="Before">The entity before the action (null for an added one).</param>
/// <param name="After">The entity after the action (null for a removed one).</param>
/// <param name="Changed">The properties whose value changed (a changed entity only).</param>
/// <param name="Person">Whose data it is: the account itself, or the person the entity belongs to (none for other data).</param>
public sealed record AuditChangeDto(
    string Entity,
    string? Key,
    AuditChangeState State,
    IReadOnlyDictionary<string, string?>? Before,
    IReadOnlyDictionary<string, string?>? After,
    IReadOnlyList<string>? Changed,
    AuditPersonDto? Person);
