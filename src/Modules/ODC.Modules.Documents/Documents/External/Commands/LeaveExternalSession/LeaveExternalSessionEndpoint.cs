using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Documents.Documents.External.Commands.LeaveExternalSession;

/// <summary>
/// <c>DELETE /api/v1/external-signing/session</c>: the browser forgets the invitation. Nothing of the server changes, so
/// there is no command behind it.
/// </summary>
internal sealed class LeaveExternalSessionEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group) => group.MapDelete("session", Handle);

    /// <summary>
    /// Removes the cookie.
    /// </summary>
    /// <param name="sessions">Removes it.</param>
    /// <param name="context">The request.</param>
    /// <returns>Nothing.</returns>
    private static NoContent Handle(ExternalSessions sessions, HttpContext context)
    {
        sessions.Delete(context);
        return TypedResults.NoContent();
    }
}
