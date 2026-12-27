using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.ReportActivity;

/// <summary>
/// <c>PUT /api/v1/auth/session/activity</c>.
/// </summary>
internal sealed class ReportActivityEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("session/activity", HandleAsync)
            .WorksDuringMaintenance("the person is at work: a maintenance ends nobody's sign-in");

    /// <summary>
    /// Reports that the person used the pointer or the keyboard: the sign-in goes on for the idle timeout from then, never
    /// past its longest time.
    /// </summary>
    /// <param name="activity">When it was.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="principal">The signed-in person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The time left.</returns>
    private static async Task<Results<Ok<SessionDto>, ProblemHttpResult>> HandleAsync(
        ActivityRequestDto activity,
        IRequestHandler<ReportActivityCommand, Result<SessionDto>> handler,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ReportActivityCommand(principal.SignInId ?? Guid.Empty, activity.SecondsAgo!.Value), cancellationToken)).ToOk();
}
