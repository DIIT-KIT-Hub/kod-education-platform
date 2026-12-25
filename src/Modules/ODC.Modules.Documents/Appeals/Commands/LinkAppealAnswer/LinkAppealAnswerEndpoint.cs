using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.LinkAppealAnswer;

/// <summary>
/// <c>PUT /api/v1/appeals/{id}/answer</c>.
/// </summary>
internal sealed class LinkAppealAnswerEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}/answer", HandleAsync)
            .RequireRateLimiting(AppealRateLimitPolicies.Appeals);

    /// <summary>
    /// Names the document that answers an appeal; once it is signed, the appeal is answered.
    /// </summary>
    /// <param name="id">The appeal.</param>
    /// <param name="body">What the user entered.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        AppealDocumentRequestDto body,
        IRequestHandler<LinkAppealAnswerCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new LinkAppealAnswerCommand(id, body.DocumentId!.Value, body.Revision!.Value), cancellationToken)).ToNoContent();
}
