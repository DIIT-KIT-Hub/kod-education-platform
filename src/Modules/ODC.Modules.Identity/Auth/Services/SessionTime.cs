using ODC.Modules.Identity.Auth.Dtos;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Services;

/// <summary>
/// Tells the client how long its sign-in still lasts.
/// </summary>
internal static class SessionTime
{
    /// <summary>
    /// Describes the time left.
    /// </summary>
    /// <param name="lifetime">The time left, or <see langword="null"/> when the sign-in ended while the request ran.</param>
    /// <returns>The time, or 401 like any request of an ended sign-in.</returns>
    public static Result<SessionDto> Describe(SignInLifetime? lifetime)
        => lifetime is null
            ? new Error("unauthenticated", Texts.T("Увійдіть, щоб продовжити."), ErrorType.Unauthorized)
            : new SessionDto((int)lifetime.Left.TotalSeconds, lifetime.CanExtend);
}
