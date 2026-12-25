using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Integrations.Mcp.Queries.RefuseMcpStream;

/// <summary>
/// <c>GET</c> and <c>DELETE /api/v1/mcp</c>.
/// </summary>
internal sealed class RefuseMcpStreamEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapMethods(string.Empty, [HttpMethods.Get, HttpMethods.Delete], Handle);

    /// <summary>
    /// Says that the server opens no stream and keeps no session: the protocol asks for exactly this answer, and a client then
    /// goes on with <c>POST</c> alone.
    /// </summary>
    /// <param name="response">The response.</param>
    /// <returns>405.</returns>
    private static ProblemHttpResult Handle(HttpResponse response)
    {
        response.Headers.Allow = HttpMethods.Post;
        return TypedResults.Problem(
            detail: Texts.T("Адреса MCP приймає лише запити POST."),
            statusCode: StatusCodes.Status405MethodNotAllowed,
            extensions: new Dictionary<string, object?> { ["code"] = "method_not_allowed" });
    }
}
