using System.Net.Mime;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using ODC.Modules.Integrations.Mcp.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Security;
using ODC.Platform.Shared.Email;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Mcp.Queries.AnswerMcpMessage;

/// <summary>
/// <c>POST /api/v1/mcp</c>.
/// </summary>
internal sealed class AnswerMcpMessageEndpoint : IEndpoint
{
    /// <summary>
    /// The longest body in bytes.
    /// </summary>
    public const int MaxBody = 256 * 1024;

    /// <summary>
    /// The header with the version of the protocol a client agreed on.
    /// </summary>
    public const string VersionHeader = "MCP-Protocol-Version";

    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .LimitRequestSize(MaxBody)
            .WorksWhileReadOnly("a read: its tools only read documents");

    /// <summary>
    /// Whether a page of another site sent the request: a browser names the page's origin, any other program none.
    /// </summary>
    /// <param name="origin">The header <c>Origin</c>.</param>
    /// <param name="siteUrl">The address of the cabinet.</param>
    /// <returns>The result.</returns>
    internal static bool IsForeign(string origin, string siteUrl)
        => origin.Length > 0
            && !(Uri.TryCreate(siteUrl, UriKind.Absolute, out var site) && string.Equals(origin, site.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Writes an answer of the server. A batch beyond the limit of the key gets the very answer of the limit of the address: 429
    /// <c>too_many_requests</c> with <c>Retry-After</c>.
    /// </summary>
    /// <param name="response">The response.</param>
    /// <param name="answer">The answer.</param>
    /// <returns>The result.</returns>
    internal static IResult ToResult(HttpResponse response, McpAnswer answer)
    {
        if (answer.RetryAfter is { } wait)
        {
            RetryAfter.Write(response, wait);
            return Problem(answer.Status, "too_many_requests", Texts.T("Забагато запитів. Спробуйте трохи пізніше."));
        }

        return answer.Body is null
            ? TypedResults.StatusCode(answer.Status)
            : TypedResults.Text(McpJson.ToBytes(answer.Body), MediaTypeNames.Application.Json, answer.Status);
    }

    /// <summary>
    /// Answers a message of the protocol, or a batch of them. It binds nothing of the body: the protocol has answers of its own
    /// for one that cannot be read.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="server">The server of the protocol.</param>
    /// <param name="email">The address of the cabinet.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>JSON-RPC, 202 when nothing is to be answered, or a problem of the transport.</returns>
    private static async Task<IResult> HandleAsync(HttpContext context, McpServer server, IOptions<EmailOptions> email, CancellationToken cancellationToken)
    {
        var request = context.Request;
        if (context.User.ApiKeyId is not { } key)
        {
            return Error.Unauthorized().ToProblem();
        }

        if (IsForeign(request.Headers.Origin.ToString(), email.Value.SiteUrl))
        {
            return Problem(StatusCodes.Status403Forbidden, "mcp_origin", Texts.T("Запит до MCP надіслала сторінка іншого сайту."));
        }

        if (request.Headers[VersionHeader] is { Count: > 0 } version && !McpServer.Versions.Contains(version.ToString(), StringComparer.Ordinal))
        {
            return Problem(StatusCodes.Status400BadRequest, "mcp_protocol_version", Texts.T("Ця версія протоколу MCP не підтримується. Підтримувані версії: {0}.", string.Join(", ", McpServer.Versions)));
        }

        if (!request.HasJsonContentType())
        {
            return Problem(StatusCodes.Status415UnsupportedMediaType, ApiEndpoints.UnsupportedMediaTypeCode, Texts.T("Повідомлення MCP має бути у форматі JSON."));
        }

        if (await ReadAsync(request, cancellationToken) is not { } body)
        {
            return Problem(StatusCodes.Status413PayloadTooLarge, "mcp_too_large", Texts.T("Повідомлення MCP завелике."));
        }

        return ToResult(context.Response, await server.AnswerAsync(body, key, cancellationToken));
    }

    /// <summary>
    /// Reads the body, at most <see cref="MaxBody"/> bytes of it.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The body, or <see langword="null"/> when it is longer.</returns>
    private static async Task<byte[]?> ReadAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (request.ContentLength > MaxBody)
        {
            return null;
        }

        using var body = new MemoryStream();
        var part = new byte[16 * 1024];
        int read;
        while ((read = await request.Body.ReadAsync(part, cancellationToken)) > 0)
        {
            if (body.Length + read > MaxBody)
            {
                return null;
            }

            await body.WriteAsync(part.AsMemory(0, read), cancellationToken);
        }

        return body.ToArray();
    }

    /// <summary>
    /// A refusal of the transport.
    /// </summary>
    /// <param name="status">The status.</param>
    /// <param name="code">The code.</param>
    /// <param name="detail">The message.</param>
    /// <returns>The problem.</returns>
    private static ProblemHttpResult Problem(int status, string code, string detail)
        => TypedResults.Problem(detail: detail, statusCode: status, extensions: new Dictionary<string, object?> { ["code"] = code });
}
