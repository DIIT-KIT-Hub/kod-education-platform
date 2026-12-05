using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Web.Modules.Identity.Auth;
using ODC.Web.Modules.Identity.Auth.Activation;
using ODC.Web.Modules.Identity.Profile;
using ODC.Web.Security;
using ODC.Web.Shared;

namespace ODC.Web.Modules.Identity;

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
        services.AddScoped<SignInFlow>();
        services.AddSingleton<SignInThrottle>();
        services.AddOptions<ActivationOptions>().BindConfiguration(ActivationOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddScoped<AccountActivationService>();
        services.AddHostedService<ActivationCleanupService>();

        // Activation codes: per address the database limits them; per client this stops sweeps over many addresses.
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<RateLimitOptions>>(static (options, settings) =>
        {
            var limit = settings.Value.Activation;
            options.AddPolicy(ActivationApi.RateLimitPolicy, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    $"activation:{ClientAddress.Key(context.Connection.RemoteIpAddress)}",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(10) }));
        });
    }
}
