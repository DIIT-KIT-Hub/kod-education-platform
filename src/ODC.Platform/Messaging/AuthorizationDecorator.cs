using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Platform.Messaging;

/// <summary>
/// Checks the <see cref="RequirePermissionAttribute"/>s of the request type before the handler runs: the user needs one
/// of the listed permissions of every attribute. Endpoints check the same permissions, so this is defence in depth
/// (OWASP API5, broken function level authorization) for requests sent from anywhere else. Object-level checks (may this
/// user see this document?) stay in the handlers. A request marked <see cref="RequiresStepUpAttribute"/> then needs a fresh
/// confirmation with a second factor (audit AUTH-01), asked only of somebody the permissions let through.
/// </summary>
/// <typeparam name="TRequest">The request.</typeparam>
/// <typeparam name="TResponse">The answer.</typeparam>
/// <param name="inner">The next step.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="stepUp">Tells whether the person confirmed lately that it is them.</param>
internal sealed class AuthorizationDecorator<TRequest, TResponse>(IRequestHandler<TRequest, TResponse> inner, ICurrentUser currentUser, IStepUp stepUp)
    : IRequestHandler<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    /// <inheritdoc />
    public async Task<TResponse> HandleAsync(TRequest request, CancellationToken cancellationToken)
    {
        foreach (var permissions in RequiredPermissions.Of(typeof(TRequest)))
        {
            if (!currentUser.IsAuthenticated || !permissions.Any(currentUser.Has))
            {
                return Refuse(Error.Forbidden(), $"needs one of: {string.Join(", ", permissions)}");
            }
        }

        if (RequiredPermissions.NeedsStepUp(typeof(TRequest)) && !await stepUp.IsConfirmedAsync(cancellationToken))
        {
            var error = new Error(RequiresStepUpAttribute.ErrorCode, Texts.T("Підтвердьте, що це Ви: введіть код із застосунку-автентифікатора або скористайтеся ключем доступу."), ErrorType.Forbidden);
            return Refuse(error, "needs a fresh confirmation with a second factor");
        }

        return await inner.HandleAsync(request, cancellationToken);
    }

    /// <summary>
    /// Refuses the request: a failed answer, or an exception when the answer type cannot carry an error.
    /// </summary>
    /// <param name="error">The error.</param>
    /// <param name="reason">What is missing (the exception's message).</param>
    /// <returns>The failed answer.</returns>
    /// <exception cref="UnauthorizedAccessException">The answer type cannot carry an error.</exception>
    private static TResponse Refuse(Error error, string reason)
        => ResultFailure<TResponse>.Create is { } fail
            ? fail(error)
            : throw new UnauthorizedAccessException($"{RequestNames.Of(typeof(TRequest))} {reason}.");
}
