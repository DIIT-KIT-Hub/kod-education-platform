using Microsoft.Extensions.Options;

namespace ODC.Modules.Identity.Auth.Options;

/// <summary>
/// The rules of <see cref="SignInThrottleOptions"/> that span several values (each value's range is a data annotation): the
/// first wait no longer than the longest, a source that waits before its address locks, and a lock shorter than the window
/// it is counted in — otherwise the window would end with the lock and a guesser would get a fresh allowance after every lock.
/// </summary>
internal sealed class SignInSettings : IValidateOptions<SignInThrottleOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, SignInThrottleOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        List<string> failures = [];
        if (options.FirstDelay > options.MaxDelay)
        {
            failures.Add("Authentication:SignIn:FirstDelay must not be longer than MaxDelay.");
        }

        if (options.FreeFailures > options.AccountLockThreshold)
        {
            failures.Add("Authentication:SignIn:FreeFailures must not be above AccountLockThreshold: one guessing source would lock the address for every new device before it ever waited itself.");
        }

        if (options.AccountLockout >= options.AccountWindow)
        {
            failures.Add("Authentication:SignIn:AccountLockout must be shorter than AccountWindow: a guesser would get a fresh allowance after every lock.");
        }

        if (options.KnownDeviceLockThreshold > options.AccountLockThreshold)
        {
            failures.Add("Authentication:SignIn:KnownDeviceLockThreshold must not be above AccountLockThreshold: a stolen device cookie would buy more guesses than everywhere else together.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
