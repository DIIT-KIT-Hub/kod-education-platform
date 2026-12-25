using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.CaseFiles.Dtos;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.CreateCaseFile;

/// <summary>
/// <c>POST /api/v1/case-files</c>.
/// </summary>
internal sealed class CreateCaseFileEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .RequirePermission(Permissions.Documents.KeepCaseFiles)
            .RequireRateLimiting(CaseFileRateLimitPolicies.CaseFiles);

    /// <summary>
    /// Adds a case (409 <c>casefile_index_taken</c>, 400 <c>casefile_limit</c>).
    /// </summary>
    /// <param name="body">The case.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        CaseFileRequestDto body,
        IRequestHandler<CreateCaseFileCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CreateCaseFileCommand(body.Year, body.ToDetails()), cancellationToken))
            .ToCreated(static id => $"{ApiRoutes.Root}/case-files/{id}");
}
