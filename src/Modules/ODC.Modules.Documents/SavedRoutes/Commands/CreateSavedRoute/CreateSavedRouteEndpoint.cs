using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.SavedRoutes.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.SavedRoutes.Commands.CreateSavedRoute;

/// <summary>
/// <c>POST /api/v1/saved-routes</c>.
/// </summary>
internal sealed class CreateSavedRouteEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync);

    /// <summary>
    /// Keeps a signing route under a name (a shared one needs <c>documents.routes</c>).
    /// </summary>
    /// <param name="body">The route.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        SavedRouteRequestDto body,
        IRequestHandler<CreateSavedRouteCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(
            new CreateSavedRouteCommand(body.Name, body.IsShared!.Value, new SignatureChoiceDto(body.SignatureFormat, body.SignaturePackaging, body.SignatureLevel, body.SignatureInternational!.Value), RouteStageInputDto.Read(body.Stages), body.ForTypeId),
            cancellationToken)).ToCreated(static id => $"{ApiRoutes.Root}/saved-routes/{id}");
}
