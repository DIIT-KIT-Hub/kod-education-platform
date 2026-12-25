using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.UpdateNonWorkingDay;

/// <summary>
/// <c>PUT /api/v1/non-working-days/{id}</c>.
/// </summary>
internal sealed class UpdateNonWorkingDayEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}", HandleAsync)
            .RequireRateLimiting(AppealRateLimitPolicies.Appeals);

    /// <summary>
    /// Changes a day of the calendar (409 <c>non_working_day_taken</c>).
    /// </summary>
    /// <param name="id">The row of the calendar.</param>
    /// <param name="body">What the user entered.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        NonWorkingDayRequestDto body,
        IRequestHandler<UpdateNonWorkingDayCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateNonWorkingDayCommand(id, body.Day!.Value, body.Name), cancellationToken)).ToNoContent();
}
