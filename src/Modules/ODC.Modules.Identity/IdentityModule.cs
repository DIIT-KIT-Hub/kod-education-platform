using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Activation.Controllers;
using ODC.Modules.Identity.Auth.Activation.Domain;
using ODC.Modules.Identity.Auth.Activation.Options;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Modules.Identity.Auth.Options;
using ODC.Modules.Identity.Auth.Services;
using ODC.Modules.Identity.Profile.Controllers;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Modules;
using ODC.Platform.Security;
using ODC.Platform.Shared.Identity;

namespace ODC.Modules.Identity;

/// <summary>
/// The account of a person: sign-in with the authenticator, activation, language, sessions and the profile.
/// </summary>
public sealed class IdentityModule : IModule
{
    /// <inheritdoc />
    public string Name => "Identity";

    /// <inheritdoc />
    public ModuleData Data { get; } = new(
        [typeof(ActivationChallenge)],
        []);

    /// <inheritdoc />
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<ProfileAccount>();
        services.AddSingleton<EmailConfirmations>();

        // The codes that confirm a changed address: per person, each is an e-mail (review R1-X01).
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<RateLimitOptions>>(static (options, settings) =>
        {
            var limit = settings.Value.EmailConfirmations;
            options.AddPolicy(ProfileController.EmailConfirmationsPolicy, context => PersonRateLimits.Within(context, ProfileController.EmailConfirmationsPolicy, limit, TimeSpan.FromHours(1)));
        });
        services.AddScoped<SignInFlow>();
        services.AddScoped<KnownDevices>();
        services.AddScoped<PasskeyCeremonies>();
        services.AddSingleton<SignInThrottle>();
        services.AddOptions<SignInThrottleOptions>().BindConfiguration(SignInThrottleOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<IValidateOptions<SignInThrottleOptions>, SignInSettings>();
        services.AddOptions<ActivationOptions>().BindConfiguration(ActivationOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<IValidateOptions<ActivationOptions>, ActivationSettings>();
        services.AddScoped<AccountActivationService>();
        services.AddScoped<IActivationRequests, ActivationRequests>();
        services.AddHostedService<ActivationCleanupService>();

        // Activation codes: per address the database limits them; per client this stops sweeps over many addresses.
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<RateLimitOptions>>(static (options, settings) =>
        {
            var limit = settings.Value.Activation;
            options.AddPolicy(AccountActivationController.RateLimitPolicy, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    $"activation:{ClientAddress.Key(context.Connection.RemoteIpAddress)}",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(10) }));
        });
    }
}
