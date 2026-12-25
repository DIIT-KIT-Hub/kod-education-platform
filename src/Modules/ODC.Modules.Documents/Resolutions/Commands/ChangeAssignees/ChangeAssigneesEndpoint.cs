using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Commands.ChangeAssignees;

/// <summary>
/// <c>PUT /api/v1/resolutions/{id}/assignees</c>.
/// </summary>
internal sealed class ChangeAssigneesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}/assignees", HandleAsync)
            .RequireRateLimiting(ResolutionRateLimitPolicies.Resolutions);

    /// <summary>
    /// Changes the people of a resolution; whoever reported already stays as they are.
    /// </summary>
    /// <param name="id">The resolution.</param>
    /// <param name="body">The people.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        ResolutionAssigneesRequestDto body,
        IRequestHandler<ChangeAssigneesCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ChangeAssigneesCommand(id, [.. body.Assignees.Select(static a => new ResolutionPerson(a.UserId!.Value, a.Part!.Value))], body.Revision!.Value), cancellationToken)).ToNoContent();
}
