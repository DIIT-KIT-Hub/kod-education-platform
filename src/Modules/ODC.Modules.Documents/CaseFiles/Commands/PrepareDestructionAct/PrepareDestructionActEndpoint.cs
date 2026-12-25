using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.PrepareDestructionAct;

/// <summary>
/// <c>POST /api/v1/destruction-acts</c>.
/// </summary>
internal sealed class PrepareDestructionActEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .RequirePermission(Permissions.Documents.KeepCaseFiles)
            .RequireRateLimiting(CaseFileRateLimitPolicies.DestructionActs);

    /// <summary>
    /// Prepares an act for two other people to approve (409 <c>legal_hold</c>, 409 <c>destruction_act_changed</c>). Nothing is destroyed.
    /// </summary>
    /// <param name="body">The cases.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        DestructionActRequestDto body,
        IRequestHandler<PrepareDestructionActCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new PrepareDestructionActCommand(body.CaseFileIds, body.Note), cancellationToken))
            .ToCreated(static id => $"{ApiRoutes.Root}/destruction-acts/{id}");
}
