using System.Globalization;
using System.Text.Json.Nodes;
using ODC.Modules.Integrations.Mcp.Services;
using ODC.Platform.Security;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Protocol.Services;

/// <summary>
/// The answers of the protocol. Its refusals have a form of their own (RFC 7644, §3.12): the addresses of SCIM are the only
/// ones of the API that answer without problem details, since the identity systems read nothing else.
/// </summary>
internal static class ScimAnswers
{
    /// <summary>
    /// Answers with a resource or a message.
    /// </summary>
    /// <param name="body">The body.</param>
    /// <param name="status">The status.</param>
    /// <returns>The answer.</returns>
    public static IResult Json(JsonObject body, int status = StatusCodes.Status200OK)
        => TypedResults.Text(McpJson.ToBytes(body), ScimNames.MediaType, status);

    /// <summary>
    /// Refuses a request.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="error">The error.</param>
    /// <returns>The answer.</returns>
    public static IResult Refuse(HttpContext context, Error error)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(error);
        if (error.Type is ErrorType.TooManyRequests or ErrorType.Unavailable)
        {
            RetryAfter.Write(context.Response, error.RetryAfter ?? RetryAfter.Default);
        }

        return Refusal(StatusOf(error), ScimErrors.TypeOf(error), error.Message);
    }

    /// <summary>
    /// Builds a refusal.
    /// </summary>
    /// <param name="status">The status.</param>
    /// <param name="type">The <c>scimType</c>, if the protocol has one.</param>
    /// <param name="detail">What is wrong.</param>
    /// <returns>The answer.</returns>
    public static IResult Refusal(int status, string? type, string detail)
    {
        var body = new JsonObject
        {
            ["schemas"] = new JsonArray(ScimNames.Error),
            ["status"] = status.ToString(CultureInfo.InvariantCulture),
        };
        if (type is not null)
        {
            body["scimType"] = type;
        }

        body["detail"] = detail;
        return Json(body, status);
    }

    /// <summary>
    /// The status of an error.
    /// </summary>
    /// <param name="error">The error.</param>
    /// <returns>The status.</returns>
    public static int StatusOf(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return error.Type switch
        {
            ErrorType.Conflict when error.Code == ScimErrors.Precondition => StatusCodes.Status412PreconditionFailed,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.TooManyRequests => StatusCodes.Status429TooManyRequests,
            ErrorType.Unavailable => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status400BadRequest,
        };
    }
}
