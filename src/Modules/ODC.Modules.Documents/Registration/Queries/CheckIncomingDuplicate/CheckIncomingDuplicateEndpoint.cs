using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Registration.Queries.CheckIncomingDuplicate;

/// <summary>
/// <c>POST /api/v1/incoming-documents/duplicate-checks</c>.
/// </summary>
internal sealed class CheckIncomingDuplicateEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("duplicate-checks", HandleAsync)
            .RequireRateLimiting(RegistrationRateLimitPolicies.Registrations)
            .WorksWhileReadOnly("a read: a check whose correspondent travels in the body");

    /// <summary>
    /// Tells whether the same document of a correspondent is registered already.
    /// </summary>
    /// <param name="body">The correspondent, the number and the date.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The earlier registration, if there is one.</returns>
    private static async Task<Results<Ok<IncomingDuplicateDto>, ProblemHttpResult>> HandleAsync(
        IncomingDuplicateRequestDto body,
        IRequestHandler<CheckIncomingDuplicateQuery, Result<IncomingDuplicateDto>> handler,
        CancellationToken cancellationToken)
    {
        var facts = new RegistrationFacts(body.CorrespondentId, body.CorrespondentName, body.CorrespondentNumber, body.CorrespondentDate);
        return (await handler.HandleAsync(new CheckIncomingDuplicateQuery(facts), cancellationToken)).ToOk();
    }
}
