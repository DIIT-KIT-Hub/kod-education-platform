using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.CreateNonWorkingDay;

/// <summary>
/// <c>POST /api/v1/non-working-days</c>.
/// </summary>
internal sealed class CreateNonWorkingDayEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .RequireRateLimiting(AppealRateLimitPolicies.Appeals);

    /// <summary>
    /// Adds a day to the calendar (409 <c>non_working_day_taken</c>). The deadlines counted before stay.
    /// </summary>
    /// <param name="body">What the user entered.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        NonWorkingDayRequestDto body,
        IRequestHandler<CreateNonWorkingDayCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CreateNonWorkingDayCommand(body.Day!.Value, body.Name), cancellationToken)).ToCreated(static created => $"{ApiRoutes.Root}/non-working-days/{created}");
}
