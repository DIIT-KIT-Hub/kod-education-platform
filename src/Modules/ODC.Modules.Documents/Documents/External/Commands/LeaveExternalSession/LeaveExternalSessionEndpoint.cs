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
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("session", Handle)
            .WorksWhileReadOnly("the browser forgets its visit; nothing of the server changes");

    /// <summary>
    /// Removes the cookie.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>Nothing.</returns>
    private static NoContent Handle(HttpContext context)
    {
        ExternalSessions.Delete(context);
        return TypedResults.NoContent();
    }
}
