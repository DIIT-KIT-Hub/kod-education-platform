using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Profile.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.UpdateColors;

/// <summary>
/// <c>PUT /api/v1/profile/colors</c>.
/// </summary>
internal sealed class UpdateColorsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("colors", HandleAsync);

    /// <summary>
    /// Replaces the person's own colours of the interface, one palette per theme; the auth context carries them.
    /// </summary>
    /// <param name="colors">The palettes; a theme without one goes back to the cabinet's colours.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204; 400 for a colour that is not <c>#rrggbb</c>.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        InterfaceColorsDto colors,
        IRequestHandler<UpdateColorsCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateColorsCommand(colors), cancellationToken)).ToNoContent();
}
