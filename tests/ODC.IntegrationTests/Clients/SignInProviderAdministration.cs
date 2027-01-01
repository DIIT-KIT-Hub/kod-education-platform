using ODC.Modules.Identity.Auth.Sso.Commands.UpdateSignInProvider;
using ODC.Modules.Identity.Auth.Sso.Dtos;
using ODC.Modules.Identity.Auth.Sso.Queries.ListSignInProviders;

namespace ODC.IntegrationTests.Clients;

/// <summary>
/// The administration of the sign-in providers through the API (the platform administrator's forms).
/// </summary>
public static class SignInProviderAdministration
{
    /// <summary>
    /// The address of the providers.
    /// </summary>
    private const string Providers = "/api/v1/sign-in-providers";

    /// <summary>
    /// Changes a provider the way the form does: from the settings as they are now.
    /// </summary>
    /// <param name="admin">The platform administrator, freshly confirmed.</param>
    /// <param name="provider">The provider.</param>
    /// <param name="settings">What it becomes.</param>
    /// <returns>The answer.</returns>
    public static async Task<HttpResponseMessage> UpdateAsync(ApiClient admin, Guid provider, SignInProviderRequestDto settings)
    {
        ArgumentNullException.ThrowIfNull(admin);
        ArgumentNullException.ThrowIfNull(settings);
        var shown = (await admin.GetAsync<SignInProvidersDto>(Providers)).Items.Single(p => p.Id == provider);
        return await admin.PutAsync(
            $"{Providers}/{provider}",
            new UpdateSignInProviderRequestDto(settings.Name, settings.Issuer, settings.ClientId, settings.ClientSecret, settings.Domains, settings.IsEnabled, shown.Revision, settings.Kind, settings.BaseDn, settings.MailAttribute, settings.Saml));
    }
}
