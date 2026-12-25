using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Queries.GetDestructionAct;

/// <summary>
/// <c>GET /api/v1/destruction-acts/{id}</c>.
/// </summary>
internal sealed class GetDestructionActEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}", HandleAsync)
            .RequirePermission(Permissions.Documents.KeepCaseFiles, Permissions.Documents.Destroy);

    /// <summary>
    /// Returns an act with its cases, approvals and progress.
    /// </summary>
    /// <param name="id">The act.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Its details.</returns>
    private static async Task<Results<Ok<DestructionActDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetDestructionActQuery, Result<DestructionActDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetDestructionActQuery(id), cancellationToken)).ToOk();
}
