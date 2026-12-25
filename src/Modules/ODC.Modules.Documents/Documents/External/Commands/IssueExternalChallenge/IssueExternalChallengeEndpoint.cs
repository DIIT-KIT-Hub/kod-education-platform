using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Commands.IssueExternalChallenge;

/// <summary>
/// <c>POST /api/v1/external-signing/challenge</c>.
/// </summary>
internal sealed class IssueExternalChallengeEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group) => group.MapPost("challenge", HandleAsync);

    /// <summary>
    /// Makes a statement.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The statement with its token.</returns>
    private static async Task<Results<Ok<ExternalChallengeDto>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<IssueExternalChallengeCommand, Result<ExternalChallengeDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new IssueExternalChallengeCommand(), cancellationToken)).ToOk();
}
