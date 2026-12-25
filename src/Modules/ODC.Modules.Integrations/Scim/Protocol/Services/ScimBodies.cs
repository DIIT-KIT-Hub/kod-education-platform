using System.Text.Json;
using ODC.Modules.Integrations.Mcp.Services;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Integrations.Scim.Protocol.Services;

/// <summary>
/// Reads the body of a request. The endpoints bind nothing of it: the protocol has answers of its own for one that cannot be
/// read.
/// </summary>
internal static class ScimBodies
{
    /// <summary>
    /// The longest body in bytes.
    /// </summary>
    public const int MaxBody = 256 * 1024;

    /// <summary>
    /// Reads a JSON object.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The object, or the refusal.</returns>
    public static async Task<(JsonElement Body, IResult? Refusal)> ReadAsync(HttpContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var request = context.Request;
        if (!request.HasJsonContentType())
        {
            return (default, ScimAnswers.Refusal(StatusCodes.Status415UnsupportedMediaType, null, Texts.T("Тіло запиту SCIM має бути у форматі JSON.")));
        }

        if (await ReadBytesAsync(request, cancellationToken) is not { } bytes)
        {
            return (default, ScimAnswers.Refusal(StatusCodes.Status413PayloadTooLarge, null, Texts.T("Тіло запиту SCIM завелике.")));
        }

        return McpJson.TryParse(bytes, out var body) && body.ValueKind == JsonValueKind.Object
            ? (body, null)
            : (default, ScimAnswers.Refuse(context, ScimErrors.Syntax()));
    }

    /// <summary>
    /// Reads at most <see cref="MaxBody"/> bytes.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The bytes, or <see langword="null"/> when there are more.</returns>
    private static async Task<byte[]?> ReadBytesAsync(HttpRequest request, CancellationToken cancellationToken)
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
}
