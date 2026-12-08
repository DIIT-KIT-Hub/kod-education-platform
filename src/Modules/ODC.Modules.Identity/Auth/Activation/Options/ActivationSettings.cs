using Microsoft.Extensions.Options;

namespace ODC.Modules.Identity.Auth.Activation.Options;

/// <summary>
/// The rules of <see cref="ActivationOptions"/> that span several values (each value's range is a data annotation,
/// review R1-T05): the first pause no longer than the longest, the ceiling not below the wrong codes of one pause, and
/// the password step not shorter than a code.
/// </summary>
internal sealed class ActivationSettings : IValidateOptions<ActivationOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, ActivationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        List<string> failures = [];
        if (options.FirstAccountPause > options.LongestAccountPause)
        {
            failures.Add("Authentication:Activation:FirstAccountPause must not be longer than LongestAccountPause.");
        }

        if (options.MaxFailedAttemptsInTotal < options.MaxFailedAttemptsPerAccount)
        {
            failures.Add("Authentication:Activation:MaxFailedAttemptsInTotal must not be below MaxFailedAttemptsPerAccount: the account would wait for a new invitation before its first pause.");
        }

        if (options.MaxFailedAttemptsPerAccount < options.MaxFailedAttempts)
        {
            failures.Add("Authentication:Activation:MaxFailedAttemptsPerAccount must not be below MaxFailedAttempts: one code would pause the account before it is used up.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
