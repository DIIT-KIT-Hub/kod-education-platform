using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ODC.Modules.People.Audit.Queries.ListAuditEntries;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Audit.Controllers;

/// <summary>
/// The audit trail.
/// </summary>
[Route("api/v1/audit-entries")]
[EnableRateLimiting(RateLimitPolicies.ExpensiveReads)]
[RequirePermission(Permissions.Audit.View)]
internal sealed class AuditEntriesController : ApiControllerBase
{
    /// <summary>
    /// Lists audit entries, newest first.
    /// </summary>
    /// <param name="query">Paging and filters.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A page of entries.</returns>
    [HttpGet]
    public async Task<Results<Ok<PagedResult<AuditEntryDto>>, ProblemHttpResult>> ListAuditEntriesAsync(
        [FromQuery] ListAuditEntriesQuery query,
        IRequestHandler<ListAuditEntriesQuery, Result<PagedResult<AuditEntryDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(query, cancellationToken)).ToOk();
}
