using Microsoft.AspNetCore.Antiforgery;
using ODC.Platform.Security;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Endpoints;

/// <summary>
/// Requires a valid antiforgery token (header <c>X-CSRF-TOKEN</c>) on every state-changing API request: POST, PUT,
/// PATCH and DELETE. The token comes with the authentication context and is bound to the signed-in identity. Applied to
/// every address of the modules (<see cref="ApiEndpoints.MapModules"/>), so an endpoint cannot forget it. A request the browser
/// itself marks as sent by a page of another origin (<c>Sec-Fetch-Site</c>, which no page can forge) is refused whatever
/// token it carries: the cabinet's API has no other client in a browser. Only an address the browser itself calls goes
/// without (<see cref="WithoutAntiforgeryAttribute"/>), and a request signed in with an API key (<see cref="ApiKeyDefaults"/>)
/// or with the token of a provisioning connection (<see cref="ScimDefaults"/>):
/// the token guards against a page that uses the cookies a browser adds by itself, and such a request is authenticated by
/// its own header alone, never by a cookie.
/// </summary>
/// <param name="antiforgery">The antiforgery service.</param>
internal sealed class AntiforgeryEndpointFilter(IAntiforgery antiforgery) : IEndpointFilter
{
    /// <inheritdoc />
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        var method = context.HttpContext.Request.Method;
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method) || HttpMethods.IsTrace(method)
            || context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<WithoutAntiforgeryAttribute>() is not null
            || context.HttpContext.User.ApiKeyId is not null
            || context.HttpContext.User.ScimConnectionId is not null)
        {
            return await next(context);
        }

        if (context.HttpContext.Request.Headers["Sec-Fetch-Site"].ToString() is "cross-site" or "same-site"
            || !await antiforgery.IsRequestValidAsync(context.HttpContext))
        {
            return TypedResults.Problem(
                detail: Texts.T("Сторінка застаріла. Оновіть її та повторіть дію."),
                statusCode: StatusCodes.Status400BadRequest,
                extensions: new Dictionary<string, object?> { ["code"] = "antiforgery" });
        }

        return await next(context);
    }
}
