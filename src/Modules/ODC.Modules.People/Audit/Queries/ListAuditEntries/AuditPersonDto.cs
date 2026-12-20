namespace ODC.Modules.People.Audit.Queries.ListAuditEntries;

/// <summary>
/// A person of the audit trail as they are now: who acted, or whose data an action changed.
/// </summary>
/// <param name="Id">The account.</param>
/// <param name="FullName">The full name.</param>
/// <param name="PhotoId">The profile photo.</param>
/// <param name="Workplace">Where they work: the position with its unit and the organization, as far as the reader may
/// know them; nothing for an account without a place of work.</param>
public sealed record AuditPersonDto(Guid Id, string FullName, Guid? PhotoId, string? Workplace);
