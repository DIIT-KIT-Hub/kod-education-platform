using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Queries.GetExternalSession;

/// <summary>
/// <c>GET /api/v1/external-signing/session</c>.
/// </summary>
internal sealed class GetExternalSessionEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group) => group.MapGet("session", HandleAsync);

    /// <summary>
    /// Tells where the visit stands and gives its antiforgery token: a new one after the code was entered, since the token
    /// belongs to the identity of the request.
    /// </summary>
    /// <param name="antiforgery">Issues the token.</param>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The state of the visit.</returns>
    private static async Task<Ok<ExternalSessionDto>> HandleAsync(IAntiforgery antiforgery, HttpContext context, CancellationToken cancellationToken)
    {
        // The handler needs the database of an organization, which only an invitation names.
        ExternalVisitDto? visit = null;
        if (context.User.ExternalInvitationId is not null)
        {
            var handler = context.RequestServices.GetRequiredService<IRequestHandler<GetExternalVisitQuery, Result<ExternalVisitDto>>>();
            var result = await handler.HandleAsync(new GetExternalVisitQuery(), cancellationToken);
            visit = result.IsSuccess ? result.Value : null;
        }

        return TypedResults.Ok(new ExternalSessionDto(antiforgery.GetAndStoreTokens(context).RequestToken ?? string.Empty, visit));
    }
}
