using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Activation.Domain;
using ODC.Modules.Identity.Auth.Activation.Endpoints;
using ODC.Modules.Identity.Auth.Activation.Options;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Modules.Identity.Auth.Endpoints;
using ODC.Modules.Identity.Auth.Ldap.Domain;
using ODC.Modules.Identity.Auth.Ldap.Options;
using ODC.Modules.Identity.Auth.Ldap.Services;
using ODC.Modules.Identity.Auth.Options;
using ODC.Modules.Identity.Auth.Saml.Services;
using ODC.Modules.Identity.Auth.Services;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Modules.Identity.Auth.Sso.Endpoints;
using ODC.Modules.Identity.Auth.Sso.Services;
using ODC.Modules.Identity.Profile.Domain;
using ODC.Modules.Identity.Profile.Endpoints;
using ODC.Modules.Identity.Profile.Options;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Infrastructure.Net;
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
        [typeof(ActivationChallenge), typeof(UserPalette), typeof(IdentityProvider), typeof(IdentityProviderDomain)],
        [],
        static builder =>
        {
            builder.Properties<IdentityProviderKind>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<DirectoryMailAttribute>().HaveConversion<string>().HaveMaxLength(32);
        });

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
        services.AddBackgroundWork<ActivationCleanupService>(WorkPlace.Worker, DuringMaintenance.Pauses);
        AddSso(services);
        AddLdap(services);

        // Activation codes: per address the database limits them; per client the host's general limits stop sweeps over many
        // addresses, the client first and the wider networks of an IPv6 one after it. The policy only marks the endpoint for
        // them: a limit of its own would be asked last, when the networks had counted the request already (review R4-C02).
        services.Configure<RateLimiterOptions>(static options =>
            options.AddPolicy(RateLimitPolicies.Activation, static _ => RateLimitPartition.GetNoLimiter(RateLimitPolicies.Activation)));
    }

    /// <inheritdoc />
    /// <remarks>
    /// The photo alone: it is the one address of the account that reads a stranger's file, so it stays with the files, the
    /// scanner and the processing of images. Everything else of this module is the authentication server's.
    /// </remarks>
    public void MapEndpoints(IEndpointRouteBuilder endpoints) => endpoints.MapProfilePhoto();

    /// <inheritdoc />
    public void MapAuthEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapAccountActivation();
        endpoints.MapAuth();
        endpoints.MapStepUp();
        endpoints.MapAuthenticator();
        endpoints.MapPasskeys();
        endpoints.MapSessions();
        endpoints.MapProfile();
        endpoints.MapSso();
        endpoints.MapSignInProviders();
        endpoints.MapSignInLinks();
    }

    /// <summary>
    /// Registers the sign-in with the password of an organization's directory (off until the operator names a host).
    /// </summary>
    /// <param name="services">The services.</param>
    private static void AddLdap(IServiceCollection services)
    {
        services.AddOptions<LdapOptions>().BindConfiguration(LdapOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<IValidateOptions<LdapOptions>, LdapSettings>();
        services.AddSingleton<LdapTrust>();
        services.AddSingleton<LdapLane>();
        services.AddSingleton<ILdapClient, LdapClient>();
        services.AddScoped<DirectoryAccounts>();
        services.AddScoped<DirectorySignIn>();
        services.AddScoped<DirectoryProbe>();
    }

    /// <summary>
    /// Registers the sign-in at the providers of the organizations.
    /// </summary>
    /// <param name="services">The services.</param>
    private static void AddSso(IServiceCollection services)
    {
        services.AddSingleton<SsoSecrets>();
        services.AddSingleton<SsoButtons>();
        services.AddSingleton<SsoClient>();
        services.AddSingleton<SsoDirectory>();
        services.AddSingleton<SsoTokens>();
        services.AddScoped<SsoCeremonies>();
        services.AddScoped<SsoAccounts>();
        services.AddScoped<SsoLanding>();
        services.AddSingleton<SamlAssertions>();

        // Reads the master, so every process tells of it: a stopped one hides nothing.
        services.AddSingleton<SamlCertificateWatch>();
        services.AddHealthChecks().AddCheck<SamlCertificateHealthCheck>("sign-in-certificates", tags: [HealthCheckTags.Ready]);
        services.AddScoped<SignInProviders>();

        // An administrator types the issuer and the provider's documents name the other addresses: public ones only, no
        // redirect to another, no cookies or proxy, a bound on the answer and one deadline.
        services
            .AddHttpClient(SsoClient.ClientName, static client =>
            {
                client.Timeout = SsoClient.Timeout;
                client.MaxResponseContentBufferSize = SsoClient.MaxAnswer;
            })
            .RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(static () => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                AutomaticDecompression = DecompressionMethods.None,
                ConnectCallback = PublicAddresses.ConnectAsync,
                MaxResponseHeadersLength = 16,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                UseCookies = false,
                UseProxy = false,
            });
    }
}
