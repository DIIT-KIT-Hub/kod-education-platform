using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Queries.GetProfile;

/// <summary>
/// <c>GET /api/v1/profile</c>.
/// </summary>
internal sealed class GetProfileEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => ProfileAccount.MapProfile(api).MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Gets the profile.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The profile.</returns>
    private static async Task<Results<Ok<ProfileDto>, ProblemHttpResult>> HandleAsync(IRequestHandler<GetProfileQuery, Result<ProfileDto>> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetProfileQuery(), cancellationToken)).ToOk();
}
