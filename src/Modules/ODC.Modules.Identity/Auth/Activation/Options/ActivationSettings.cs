using Microsoft.Extensions.Options;

namespace ODC.Modules.Identity.Auth.Activation.Options;

/// <summary>
/// The rules of <see cref="ActivationOptions"/> that span several values (each value's range is a data annotation,
/// review R1-T05): the first pause no longer than the longest, the ceiling not below the wrong codes of one pause, the
/// wrong codes of one pause not below those of one request, and the ceilings of an address above the budgets of one
/// network (review R1-N01: one network must never use up what the owner's network needs).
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
            failures.Add("Authentication:Activation:MaxFailedAttemptsInTotal must not be below MaxFailedAttemptsPerAccount: the account would get long codes before its first pause.");
        }

        if (options.MaxFailedAttemptsPerAccount < options.MaxFailedAttempts)
        {
            failures.Add("Authentication:Activation:MaxFailedAttemptsPerAccount must not be below MaxFailedAttempts: one code would pause the account before it is used up.");
        }

        if (options.MaxCodesPerAddressPerHour <= options.MaxCodesPerHour)
        {
            failures.Add("Authentication:Activation:MaxCodesPerAddressPerHour must be above MaxCodesPerHour: one network would use up the codes of the address and keep the owner from getting one.");
        }

        if (options.MaxOtherBrowsersPerAddressPerHour <= options.MaxOtherBrowsersPerHour)
        {
            failures.Add("Authentication:Activation:MaxOtherBrowsersPerAddressPerHour must be above MaxOtherBrowsersPerHour: one network would use up the requests of the address and keep the owner from starting one.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
