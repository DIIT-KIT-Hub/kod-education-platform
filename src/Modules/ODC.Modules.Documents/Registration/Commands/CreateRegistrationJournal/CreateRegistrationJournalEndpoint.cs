using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Registration.Commands.CreateRegistrationJournal;

/// <summary>
/// <c>POST /api/v1/registration-journals</c>.
/// </summary>
internal sealed class CreateRegistrationJournalEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .RequirePermission(Permissions.Documents.ManageJournals)
            .RequireRateLimiting(RegistrationRateLimitPolicies.RegistrationJournals);

    /// <summary>
    /// Adds a journal (409 <c>registration_journal_taken</c> for a code or a name of another one).
    /// </summary>
    /// <param name="body">The journal.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        CreateRegistrationJournalRequestDto body,
        IRequestHandler<CreateRegistrationJournalCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CreateRegistrationJournalCommand(body.Code, body.Name, body.Flow!.Value, body.ToSettings()), cancellationToken))
            .ToCreated(static id => $"{ApiRoutes.Root}/registration-journals/{id}");
}
