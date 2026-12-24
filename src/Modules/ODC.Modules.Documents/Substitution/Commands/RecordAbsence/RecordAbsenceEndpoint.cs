using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Substitution.Commands.RecordAbsence;

/// <summary>
/// <c>POST /api/v1/members/{memberId}/absences</c>.
/// </summary>
internal sealed class RecordAbsenceEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .RequireRateLimiting(SubstitutionRateLimitPolicies.MemberAbsences);

    /// <summary>
    /// Records an absence with its substitute (409 <c>absence_overlap</c>, <c>substitute_absent</c>,
    /// <c>absence_of_substitute</c>).
    /// </summary>
    /// <param name="memberId">Who is away.</param>
    /// <param name="body">The days and the substitute.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        Guid memberId,
        AbsenceRequestDto body,
        IRequestHandler<RecordAbsenceCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RecordAbsenceCommand(memberId, body.SubstituteId!.Value, body.StartsOn!.Value, body.EndsOn!.Value, body.Note), cancellationToken))
            .ToCreated(id => $"{ApiRoutes.Root}/members/{memberId}/absences/{id}");
}
