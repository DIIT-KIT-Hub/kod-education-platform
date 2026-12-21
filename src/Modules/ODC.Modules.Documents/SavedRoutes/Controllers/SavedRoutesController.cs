using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.SavedRoutes.Commands.CreateSavedRoute;
using ODC.Modules.Documents.SavedRoutes.Commands.DeleteSavedRoute;
using ODC.Modules.Documents.SavedRoutes.Commands.UpdateSavedRoute;
using ODC.Modules.Documents.SavedRoutes.Dtos;
using ODC.Modules.Documents.SavedRoutes.Queries.ListSavedRoutes;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.SavedRoutes.Controllers;

/// <summary>
/// The saved signing routes: a person's own and the shared ones of the organization.
/// </summary>
[Route("api/v1/saved-routes")]
[RequirePermission(Permissions.Documents.Create)]
internal sealed class SavedRoutesController : ApiControllerBase
{
    /// <summary>
    /// Lists the saved routes the user may use: the personal ones first, then the shared ones.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The routes.</returns>
    [HttpGet]
    public async Task<Ok<IReadOnlyList<SavedRouteDto>>> ListSavedRoutesAsync(
        IRequestHandler<ListSavedRoutesQuery, IReadOnlyList<SavedRouteDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListSavedRoutesQuery(), cancellationToken));

    /// <summary>
    /// Keeps a signing route under a name (a shared one needs <c>documents.routes</c>).
    /// </summary>
    /// <param name="body">The route.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    [HttpPost]
    public async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> CreateSavedRouteAsync(
        SavedRouteRequestDto body,
        IRequestHandler<CreateSavedRouteCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(
            new CreateSavedRouteCommand(body.Name, body.IsShared, body.SigningMode!.Value, new SignatureChoiceDto(body.SignatureFormat, body.SignaturePackaging, body.SignatureLevel), body.SignerIds),
            cancellationToken)).ToCreated(static id => $"{ApiRoutes.Root}/saved-routes/{id}");

    /// <summary>
    /// Changes a saved route (one's own; a shared one needs <c>documents.routes</c>). Documents stay as they are.
    /// </summary>
    /// <param name="id">The saved route.</param>
    /// <param name="body">The route.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPut("{id:guid}")]
    public async Task<Results<NoContent, ProblemHttpResult>> UpdateSavedRouteAsync(
        Guid id,
        SavedRouteRequestDto body,
        IRequestHandler<UpdateSavedRouteCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(
            new UpdateSavedRouteCommand(id, body.Name, body.IsShared, body.SigningMode!.Value, new SignatureChoiceDto(body.SignatureFormat, body.SignaturePackaging, body.SignatureLevel), body.SignerIds),
            cancellationToken)).ToNoContent();

    /// <summary>
    /// Deletes a saved route (one's own; a shared one needs <c>documents.routes</c>).
    /// </summary>
    /// <param name="id">The saved route.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpDelete("{id:guid}")]
    public async Task<Results<NoContent, ProblemHttpResult>> DeleteSavedRouteAsync(
        Guid id,
        IRequestHandler<DeleteSavedRouteCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteSavedRouteCommand(id), cancellationToken)).ToNoContent();
}
