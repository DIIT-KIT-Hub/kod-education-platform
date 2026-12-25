using ODC.Modules.Documents.Registration.Options;

namespace ODC.Modules.Documents.Registration.Services;

/// <summary>
/// The names of the rate limit policies of the registration.
/// </summary>
internal static class RegistrationRateLimitPolicies
{
    /// <summary>
    /// The registrations and their corrections: at most <see cref="RegistrationRateLimitOptions.Registrations"/> per person
    /// in an hour.
    /// </summary>
    public const string Registrations = "registrations";

    /// <summary>
    /// The changes of the journals: at most <see cref="RegistrationRateLimitOptions.RegistrationJournals"/> per person in an
    /// hour.
    /// </summary>
    public const string RegistrationJournals = "registration-journals";
}
