using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Registration.Commands.DeleteRegistrationJournal;

/// <summary>
/// <c>DELETE /api/v1/registration-journals/{id}</c>.
/// </summary>
internal sealed class DeleteRegistrationJournalEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}", HandleAsync)
            .RequirePermission(Permissions.Documents.ManageJournals)
            .RequireRateLimiting(RegistrationRateLimitPolicies.RegistrationJournals);

    /// <summary>
    /// Deletes a journal: not one that holds a document or that a type names (409 <c>registration_journal_in_use</c>).
    /// </summary>
    /// <param name="id">The journal.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<DeleteRegistrationJournalCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteRegistrationJournalCommand(id), cancellationToken)).ToNoContent();
}
