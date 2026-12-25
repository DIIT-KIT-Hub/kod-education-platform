using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Letterheads.Dtos;
using ODC.Modules.Documents.Letterheads.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Letterheads.Commands.CreateLetterhead;

/// <summary>
/// <c>POST /api/v1/letterheads</c>.
/// </summary>
internal sealed class CreateLetterheadEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .RequireRateLimiting(LetterheadRateLimitPolicies.Letterheads);

    /// <summary>
    /// Adds a letterhead (409 <c>letterhead_taken</c>, 400 <c>letterhead_limit</c>).
    /// </summary>
    /// <param name="body">The letterhead.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        LetterheadRequestDto body,
        IRequestHandler<CreateLetterheadCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CreateLetterheadCommand(body.Name, body.ToContent()), cancellationToken))
            .ToCreated(static id => $"{ApiRoutes.Root}/letterheads/{id}");
}
