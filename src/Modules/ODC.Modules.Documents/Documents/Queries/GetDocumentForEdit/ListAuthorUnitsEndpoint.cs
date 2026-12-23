using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Queries.GetDocumentForEdit;

/// <summary>
/// <c>GET /api/v1/documents/author-units</c>.
/// </summary>
internal sealed class ListAuthorUnitsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("author-units", HandleAsync)
            .RequirePermission(Permissions.Documents.Create);

    /// <summary>
    /// Gets the units the user may register documents in.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The units.</returns>
    private static async Task<Ok<IReadOnlyList<UnitOptionDto>>> HandleAsync(
        IRequestHandler<ListAuthorUnitsQuery, IReadOnlyList<UnitOptionDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListAuthorUnitsQuery(), cancellationToken));
}
