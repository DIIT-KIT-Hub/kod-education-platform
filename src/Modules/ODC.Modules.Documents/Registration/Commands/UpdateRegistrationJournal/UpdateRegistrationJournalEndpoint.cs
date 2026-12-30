using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Registration.Commands.UpdateRegistrationJournal;

/// <summary>
/// <c>PUT /api/v1/registration-journals/{id}</c>.
/// </summary>
internal sealed class UpdateRegistrationJournalEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}", HandleAsync)
            .RequirePermission(Permissions.Documents.ManageJournals)
            .RequireRateLimiting(RegistrationRateLimitPolicies.RegistrationJournals);

    /// <summary>
    /// Changes a journal; the documents registered in it keep their indexes (409 <c>concurrency</c> for another revision).
    /// </summary>
    /// <param name="id">The journal.</param>
    /// <param name="body">The name and the settings.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        UpdateRegistrationJournalRequestDto body,
        IRequestHandler<UpdateRegistrationJournalCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateRegistrationJournalCommand(id, body.Name, body.ToSettings(), body.Revision), cancellationToken)).ToNoContent();
}
