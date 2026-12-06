using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Audit.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;

namespace ODC.Modules.People.Audit.Queries.ListAuditEntries;

/// <summary>
/// <c>GET /api/v1/audit-entries</c>.
/// </summary>
internal sealed class ListAuditEntriesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
        => api.MapGet("audit-entries", HandleAsync).RequirePermission(Permissions.Audit.View).WithTags("AuditEntries");

    /// <summary>
    /// Lists audit entries, newest first.
    /// </summary>
    /// <param name="query">Paging and filters.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A page of entries.</returns>
    private static async Task<Results<Ok<PagedResult<AuditEntryDto>>, ProblemHttpResult>> HandleAsync(
        [AsParameters] ListAuditEntriesQuery query,
        IRequestHandler<ListAuditEntriesQuery, Result<PagedResult<AuditEntryDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(query, cancellationToken)).ToOk();
}
