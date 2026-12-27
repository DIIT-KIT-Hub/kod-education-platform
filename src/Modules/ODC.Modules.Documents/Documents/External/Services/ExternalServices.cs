using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.External.Options;
using ODC.Platform.Modules;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Documents.External.Services;

/// <summary>
/// Registers the signing by people without an account.
/// </summary>
internal static class ExternalServices
{
    /// <summary>
    /// The window of <see cref="ExternalRateLimitOptions.ExternalCode"/>.
    /// </summary>
    private static readonly TimeSpan CodeWindow = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Adds the invitations, the cookie with its scheme, the background work and the limits.
    /// </summary>
    /// <param name="services">The services.</param>
    public static void AddExternalSigning(this IServiceCollection services)
    {
        services.AddOptions<ExternalSigningOptions>().BindConfiguration(ExternalSigningOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<IValidateOptions<ExternalSigningOptions>, ExternalSigningSettings>();
        services.AddScoped<ExternalInvitations>();
        services.AddScoped<AuthoredInvitations>();
        services.AddScoped<ExternalDesk>();
        services.AddScoped<ExternalUpkeep>();
        services.AddScoped<ExternalReminders>();
        services.AddSingleton<ExternalSessions>();
        services.AddSingleton<ExternalChallenges>();
        services.AddBackgroundWork<ExternalUpkeepService>(WorkPlace.Worker, DuringMaintenance.Pauses);

        // Wherever requests are answered, the authentication server too: the host names this scheme for every request.
        if (services.FindProcessRole().AnswersRequests)
        {
            services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, ExternalAuthenticationHandler>(ExternalSignerDefaults.AuthenticationScheme, static _ => { });
        }

        services.AddOptions<ExternalRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();

        // By the client's address whatever cookie the request brings: an open visit must not buy more guesses.
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<ExternalRateLimitOptions>>(static (options, settings) =>
            options.AddPolicy(ExternalRateLimitPolicies.ExternalCode, context => RateLimitPartition.GetFixedWindowLimiter(
                $"{ExternalRateLimitPolicies.ExternalCode}:{ClientAddress.Key(context.Connection.RemoteIpAddress)}",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = RateLimitShare.Of(context, settings.Value.ExternalCode), Window = CodeWindow })));
    }
}
