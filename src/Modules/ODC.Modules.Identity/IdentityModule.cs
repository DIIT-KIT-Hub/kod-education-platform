using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Activation.Domain;
using ODC.Modules.Identity.Auth.Activation.Endpoints;
using ODC.Modules.Identity.Auth.Activation.Options;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Modules.Identity.Auth.Endpoints;
using ODC.Modules.Identity.Auth.Options;
using ODC.Modules.Identity.Auth.Services;
using ODC.Modules.Identity.Profile.Domain;
using ODC.Modules.Identity.Profile.Endpoints;
using ODC.Modules.Identity.Profile.Options;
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
        [typeof(ActivationChallenge), typeof(UserPalette)],
        []);

    /// <inheritdoc />
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<ProfileAccount>();
        services.AddSingleton<EmailConfirmations>();
        services.AddSingleton<AuthenticatorDrafts>();

        // The codes that confirm a changed address: per person, each is an e-mail (review R1-X01).
        services.AddOptions<ProfileRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<ProfileRateLimitOptions>>(static (options, settings) =>
        {
            var limit = settings.Value.EmailConfirmations;
            options.AddPolicy(ProfileRateLimitPolicies.EmailConfirmations, context => PersonRateLimits.Within(context, ProfileRateLimitPolicies.EmailConfirmations, limit, TimeSpan.FromHours(1)));
        });
        services.AddScoped<SignInFlow>();
        services.AddScoped<KnownDevices>();
        services.AddScoped<PasskeyCeremonies>();
        services.AddSingleton<SignInThrottle>();
        services.AddSingleton<PasswordLane>();
        services.AddOptions<SignInThrottleOptions>().BindConfiguration(SignInThrottleOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<IValidateOptions<SignInThrottleOptions>, SignInSettings>();
        services.AddOptions<ActivationOptions>().BindConfiguration(ActivationOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<IValidateOptions<ActivationOptions>, ActivationSettings>();
        services.AddScoped<AccountActivationService>();
        services.AddScoped<IActivationRequests, ActivationRequests>();
        services.AddHostedService<ActivationCleanupService>();

        // Activation codes: per address the database limits them; per client the host's general limits stop sweeps over many
        // addresses, the client first and the wider networks of an IPv6 one after it. The policy only marks the endpoint for
        // them: a limit of its own would be asked last, when the networks had counted the request already (review R4-C02).
        services.Configure<RateLimiterOptions>(static options =>
            options.AddPolicy(RateLimitPolicies.Activation, static _ => RateLimitPartition.GetNoLimiter(RateLimitPolicies.Activation)));
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapAccountActivation();
        endpoints.MapAuth();
        endpoints.MapStepUp();
        endpoints.MapAuthenticator();
        endpoints.MapPasskeys();
        endpoints.MapSessions();
        endpoints.MapProfile();
    }
}
