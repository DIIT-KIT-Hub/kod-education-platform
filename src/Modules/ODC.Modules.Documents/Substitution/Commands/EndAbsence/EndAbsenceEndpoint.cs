using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Substitution.Commands.EndAbsence;

/// <summary>
/// <c>DELETE /api/v1/members/{memberId}/absences/{id}</c>.
/// </summary>
internal sealed class EndAbsenceEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}", HandleAsync)
            .RequireRateLimiting(SubstitutionRateLimitPolicies.MemberAbsences);

    /// <summary>
    /// Ends an absence now: the substitute acts for the person no more, what they decided stands.
    /// </summary>
    /// <param name="memberId">Who is away.</param>
    /// <param name="id">The absence.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid memberId,
        Guid id,
        IRequestHandler<EndAbsenceCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new EndAbsenceCommand(memberId, id), cancellationToken)).ToNoContent();
}
