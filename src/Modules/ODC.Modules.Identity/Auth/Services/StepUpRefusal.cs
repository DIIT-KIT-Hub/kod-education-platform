using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Services;

/// <summary>
/// The answers to a code that did not confirm a sensitive action of a signed-in person. The person is signed in, so they
/// may know that wrong codes locked the second factor, and until when.
/// </summary>
internal static class StepUpRefusal
{
    /// <summary>
    /// The error code of a wrong or used code.
    /// </summary>
    public const string InvalidCode = "code_invalid";

    /// <summary>
    /// The error code of a check refused while wrong codes lock the second factor, or the guard of the codes sent by e-mail
    /// (<see cref="EmailCodeRefusal"/>).
    /// </summary>
    public const string TooManyAttemptsCode = "too_many_attempts";

    /// <summary>
    /// Builds the refusal of a code that was checked, or not checked at all while the account is locked out.
    /// </summary>
    /// <param name="user">The account (with the lock the check left on it).</param>
    /// <param name="now">The current moment.</param>
    /// <returns>The error.</returns>
    public static Error Of(User user, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.LockoutEnd is { } until && until > now
            ? new Error(TooManyAttemptsCode, Texts.T("Забагато неправильних кодів. Спробуйте пізніше."), ErrorType.TooManyRequests) { RetryAfter = until - now }
            : Error.Validation(Texts.T("Код неправильний або вже використаний. Введіть наступний код із застосунку."), InvalidCode);
    }
}
