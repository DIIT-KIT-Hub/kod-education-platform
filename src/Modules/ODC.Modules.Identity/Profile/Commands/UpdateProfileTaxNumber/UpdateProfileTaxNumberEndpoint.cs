using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.UpdateProfileTaxNumber;

/// <summary>
/// <c>PUT /api/v1/profile/tax-number</c>.
/// </summary>
internal sealed class UpdateProfileTaxNumberEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => ProfileAccount.MapProfile(api).MapPut("tax-number", HandleAsync);

    /// <summary>
    /// Enters or changes the person's own taxpayer number (a platform administrator only).
    /// </summary>
    /// <param name="body">The number.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204; 400 for an invalid number; 403 <c>forbidden</c> for anyone else; 409 <c>tax_number_taken</c>.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        UpdateProfileTaxNumberRequestDto body,
        IRequestHandler<UpdateProfileTaxNumberCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateProfileTaxNumberCommand(body.TaxNumber), cancellationToken)).ToNoContent();
}
