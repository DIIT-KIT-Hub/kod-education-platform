using ODC.Web.Modules.Identity.Auth;
using ODC.Web.Modules.Identity.Profile;

namespace ODC.Web.Modules.Identity;

/// <summary>
/// The account of a person: sign-in with the authenticator, activation, language, sessions and the profile.
/// </summary>
public sealed class IdentityModule : IModule
{
    /// <inheritdoc />
    public string Name => "Identity";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<ProfileAccount>();
        services.AddScoped<SignInFlow>();
        services.AddSingleton<SignInThrottle>();
    }
}
