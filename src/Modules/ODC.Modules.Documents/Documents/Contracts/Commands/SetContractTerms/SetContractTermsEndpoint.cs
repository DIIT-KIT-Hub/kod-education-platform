using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Contracts.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Contracts.Commands.SetContractTerms;

/// <summary>
/// <c>PUT /api/v1/documents/{id}/contract</c>.
/// </summary>
internal sealed class SetContractTermsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}/contract", HandleAsync)
            .RequireRateLimiting(ContractRateLimitPolicies.ContractChanges);

    /// <summary>
    /// Fills in or changes the terms of a contract: its author while the document may be edited, a document manager after it
    /// was completed.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="body">The terms.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        ContractTermsRequestDto body,
        IRequestHandler<SetContractTermsCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new SetContractTermsCommand(id, body.ToValues(), body.ShownChangedAt, body.BasisId), cancellationToken)).ToNoContent();
}
