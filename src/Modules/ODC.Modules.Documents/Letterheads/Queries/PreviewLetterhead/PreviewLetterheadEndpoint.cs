using System.Net.Mime;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Letterheads.Dtos;
using ODC.Modules.Documents.Letterheads.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Letterheads.Queries.PreviewLetterhead;

/// <summary>
/// <c>POST /api/v1/letterheads/preview</c>.
/// </summary>
internal sealed class PreviewLetterheadEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("preview", HandleAsync)
            .Produces(StatusCodes.Status200OK, contentType: MediaTypeNames.Application.Pdf)
            .RequireRateLimiting(LetterheadRateLimitPolicies.LetterheadPreviews)
            .WorksWhileReadOnly("a read: a sample page that is not kept");

    /// <summary>
    /// Makes a sample document on a letterhead as it is typed; nothing is saved.
    /// </summary>
    /// <param name="body">The letterhead.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The PDF.</returns>
    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> HandleAsync(
        LetterheadRequestDto body,
        IRequestHandler<PreviewLetterheadQuery, Result<byte[]>> handler,
        CancellationToken cancellationToken)
    {
        var sample = await handler.HandleAsync(new PreviewLetterheadQuery(body.ToContent()), cancellationToken);
        return sample.IsSuccess ? TypedResults.Bytes(sample.Value, MediaTypeNames.Application.Pdf) : sample.Error.ToProblem();
    }
}
