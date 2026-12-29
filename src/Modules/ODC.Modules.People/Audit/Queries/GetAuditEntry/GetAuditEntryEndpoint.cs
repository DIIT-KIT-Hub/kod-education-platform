using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Audit.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Audit.Queries.GetAuditEntry;

/// <summary>
/// <c>GET /api/v1/audit-entries/{trail}/{id}</c>.
/// </summary>
internal sealed class GetAuditEntryEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{trail}/{id:guid}", HandleAsync);

    /// <summary>
    /// One audit entry with what the action changed.
    /// </summary>
    /// <param name="trail">The trail that holds the entry: <c>platform</c> for the platform's own (an entry without an
    /// organization's code), else the organization's code.</param>
    /// <param name="id">The entry.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entry; 404 for one that does not exist or is not the reader's to know of.</returns>
    private static async Task<Results<Ok<AuditEntryDto>, ProblemHttpResult>> HandleAsync(
        string trail,
        Guid id,
        IRequestHandler<GetAuditEntryQuery, Result<AuditEntryDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetAuditEntryQuery(trail, id), cancellationToken)).ToOk();
}
