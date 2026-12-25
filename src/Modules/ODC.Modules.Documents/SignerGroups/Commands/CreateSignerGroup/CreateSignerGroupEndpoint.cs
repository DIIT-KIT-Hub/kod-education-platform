using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.SignerGroups.Dtos;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.SignerGroups.Commands.CreateSignerGroup;

/// <summary>
/// <c>POST /api/v1/signer-groups</c>.
/// </summary>
internal sealed class CreateSignerGroupEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .RequirePermission(Permissions.Documents.ManageRoutes)
            .RequireRateLimiting(SubstitutionRateLimitPolicies.SignerGroups);

    /// <summary>
    /// Adds a group a step of a route may be addressed to (409 <c>signer_group_name_taken</c>, 400
    /// <c>signer_group_limit</c>).
    /// </summary>
    /// <param name="body">The group.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        SignerGroupRequestDto body,
        IRequestHandler<CreateSignerGroupCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CreateSignerGroupCommand(body.Name, body.MemberIds), cancellationToken))
            .ToCreated(static id => $"{ApiRoutes.Root}/signer-groups/{id}");
}
