using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Acquaintance.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Queries.CountAcquaintanceRecipients;

/// <summary>
/// <c>POST /api/v1/documents/{id}/acquaintance/recipient-counts</c>.
/// </summary>
internal sealed class CountAcquaintanceRecipientsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/acquaintance/recipient-counts", HandleAsync)
            .RequireRateLimiting(RateLimitPolicies.PeopleSearch)
            .RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage, Permissions.Documents.Acquaint)
            .WorksWhileReadOnly("a read: how many people a choice reaches");

    /// <summary>
    /// Counts the people a choice of units, positions, groups and people comes to. A POST only because the choice is long:
    /// nothing changes.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="body">The choice.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The numbers.</returns>
    private static async Task<Results<Ok<AcquaintanceCountDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        RecipientCountRequestDto body,
        IRequestHandler<CountAcquaintanceRecipientsQuery, Result<AcquaintanceCountDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CountAcquaintanceRecipientsQuery(id, AcquaintanceRecipientDto.ToChoices(body.Recipients), body.RequiresSignature ?? false), cancellationToken)).ToOk();
}
