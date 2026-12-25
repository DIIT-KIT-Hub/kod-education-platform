using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Queries.GetCaseFile;

/// <summary>
/// <c>GET /api/v1/case-files/{id}</c>.
/// </summary>
internal sealed class GetCaseFileEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}", HandleAsync);

    /// <summary>
    /// Returns a case.
    /// </summary>
    /// <param name="id">The case.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Its details.</returns>
    private static async Task<Results<Ok<CaseFileDetailsDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetCaseFileQuery, Result<CaseFileDetailsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetCaseFileQuery(id), cancellationToken)).ToOk();
}
