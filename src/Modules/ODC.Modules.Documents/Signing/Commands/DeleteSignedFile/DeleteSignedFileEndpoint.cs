using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Commands.DeleteSignedFile;

/// <summary>
/// <c>DELETE /api/v1/signing/files/{id}</c>.
/// </summary>
internal sealed class DeleteSignedFileEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("files/{id:guid}", HandleAsync)
            .RequirePermission(Permissions.Signing.Use);

    /// <summary>
    /// Deletes one of the current user's signed files.
    /// </summary>
    /// <param name="id">The signed file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<DeleteSignedFileCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteSignedFileCommand(id), cancellationToken)).ToNoContent();
}
