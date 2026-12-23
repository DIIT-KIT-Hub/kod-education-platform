using ODC.Modules.Identity.Auth.Services;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Services;

/// <summary>
/// The answers to a code of an e-mail (<see cref="EmailConfirmations"/>) that proved nothing, and how many wrong ones are
/// taken: the same for the confirmation of an address and for the connection of a new authenticator after a reset.
/// </summary>
internal static class EmailCodeRefusal
{
    /// <summary>
    /// The error code of a token that is not in force, not this account's or not of the address it holds now.
    /// </summary>
    public const string StaleCode = "email_confirmation_invalid";

    /// <summary>
    /// The error code of a wrong code.
    /// </summary>
    public const string WrongCode = "email_code_invalid";

    /// <summary>
    /// The limits of a guard of these codes: five wrong codes within an hour lock it for an hour, and while the failures
    /// stay at the threshold every further one locks it again (one try per lock). With at most two codes in force that is
    /// about ten chances in a million an hour of guessing.
    /// </summary>
    public static readonly SignInGuardLimits Limits = new(5, TimeSpan.FromHours(1), TimeSpan.FromHours(1));

    /// <summary>
    /// The refusal of a token that confirms nothing.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Stale()
        => Error.Validation(Texts.T("Код застарів або надісланий на іншу адресу. Надішліть новий код."), StaleCode);

    /// <summary>
    /// The refusal of a wrong code.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Wrong()
        => Error.Validation(Texts.T("Код неправильний. Перевірте лист і введіть код ще раз."), WrongCode);

    /// <summary>
    /// The refusal of a check while wrong codes lock the guard.
    /// </summary>
    /// <param name="retryAfter">How long the lock still lasts.</param>
    /// <returns>The error.</returns>
    public static Error TooManyAttempts(TimeSpan? retryAfter)
        => new(StepUpRefusal.TooManyAttemptsCode, Texts.T("Забагато неправильних кодів. Спробуйте пізніше."), ErrorType.TooManyRequests) { RetryAfter = retryAfter };
}
