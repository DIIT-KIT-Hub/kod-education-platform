using ODC.Platform.Endpoints;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Security;

/// <summary>
/// Makes signed-in users finish their account before using the cabinet: upload a profile photo. The REST API answers 403
/// until then; the client application leads the user to the same step (its pages, images and scripts stay available).
/// </summary>
/// <param name="next">The next middleware.</param>
public sealed class AccountSetupMiddleware(RequestDelegate next)
{
    /// <summary>
    /// API paths that stay available during the setup: authentication (context, language, sign-out) and the photo upload.
    /// </summary>
    private static readonly PathString[] AllowedPaths = [new(ApiRoutes.Root + "/auth"), new(ApiRoutes.Root + "/profile/photo")];

    /// <summary>
    /// The state of a maintenance (ADR 0011): every page asks for it, the page of the setup too. Only this very address:
    /// the administration of a maintenance under it waits for the photo like everything else.
    /// </summary>
    private static readonly PathString MaintenanceStatus = new(ApiRoutes.Root + "/maintenance");

    /// <summary>
    /// Processes the request.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <returns>A task that completes when the response is produced.</returns>
    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var user = context.User;
        if (user.Identity?.IsAuthenticated != true

            // Whoever signs by an invitation has no account to finish, nor does a provisioning connection.
            || user.ExternalInvitationId is not null
            || user.ScimConnectionId is not null
            || !context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
            || Array.Exists(AllowedPaths, p => context.Request.Path.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase))
            || (HttpMethods.IsGet(context.Request.Method) && context.Request.Path.Equals(MaintenanceStatus, StringComparison.OrdinalIgnoreCase)))
        {
            return next(context);
        }

        return user.PhotoId is null ? RefuseAsync(context, Texts.T("Додайте фото профілю, щоб користуватися кабінетом.")) : next(context);
    }

    /// <summary>
    /// Answers an API request with 403 problem details naming the step to finish (code <c>account_setup_required</c>).
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <param name="message">The step to finish.</param>
    /// <returns>A task that completes when the response is written.</returns>
    private static Task RefuseAsync(HttpContext context, string message)
        => TypedResults.Problem(
            title: message,
            detail: message,
            statusCode: StatusCodes.Status403Forbidden,
            extensions: new Dictionary<string, object?> { ["code"] = "account_setup_required" }).ExecuteAsync(context);
}
