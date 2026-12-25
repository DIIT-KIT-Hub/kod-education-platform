using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Acquaintance.Dtos;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Commands.StartAcquaintance;

/// <summary>
/// <c>POST /api/v1/documents/{id}/acquaintance/rounds</c>.
/// </summary>
internal sealed class StartAcquaintanceEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/acquaintance/rounds", HandleAsync)
            .RequireRateLimiting(AcquaintanceRateLimitPolicies.Acquaintance)
            .RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage, Permissions.Documents.Acquaint);

    /// <summary>
    /// Brings a signed or approved document to the notice of up to 2000 people.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="body">The people, the last day and the note.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the round; 400 <c>acquaintance_too_many</c>; 409 <c>acquaintance_not_completed</c>.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        StartAcquaintanceRequestDto body,
        IRequestHandler<StartAcquaintanceCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new StartAcquaintanceCommand(id, AcquaintanceRecipientDto.ToChoices(body.Recipients), body.DueDay, body.Note, body.RequiresSignature ?? false), cancellationToken))
            .ToCreated(round => $"{ApiRoutes.Root}/documents/{id}/acquaintance/rounds/{round}");
}
