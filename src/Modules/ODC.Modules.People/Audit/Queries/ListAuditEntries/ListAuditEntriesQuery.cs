using ODC.Modules.People.Audit.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Audit.Queries.ListAuditEntries;

/// <summary>
/// Paging and filter parameters of the audit trail.
/// </summary>
[RequirePermission(Permissions.Audit.View)]
public sealed record ListAuditEntriesQuery : PageRequest, IQuery<Result<PagedResult<AuditEntryDto>>>
{
    /// <summary>
    /// Gets the action code prefix filter (e.g. <c>auth.</c>).
    /// </summary>
    public string? Action { get; init; }

    /// <summary>
    /// Gets the start of the period (inclusive).
    /// </summary>
    public DateOnly? From { get; init; }

    /// <summary>
    /// Gets the end of the period (inclusive).
    /// </summary>
    public DateOnly? To { get; init; }

    /// <summary>
    /// Gets the trail: <c>platform</c> for the platform's own, an organization's code for that
    /// organization's trail with the platform's entries about it, nothing for every trail.
    /// </summary>
    public string? Trail { get; init; }

    /// <summary>
    /// Gets the total the client already holds for the same filters (counted with an earlier page): a page after the
    /// first then counts no trail that goes on past it, and its total is this one, never below the entries the page's
    /// reads show to exist (exact again when every trail ended within them). The first page always counts.
    /// </summary>
    public int? KnownTotal { get; init => field = value is null ? null : Math.Max(0, value.Value); }
}
