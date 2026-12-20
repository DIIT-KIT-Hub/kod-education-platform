using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using ODC.Platform.Shared.Email;

namespace ODC.Platform.Infrastructure.Identity.SignIn;

/// <summary>
/// The rules of the passkeys (WebAuthn), fixed by the cabinet's public address (<see cref="EmailOptions.SiteUrl"/>) and
/// never by a request: a passkey belongs to the host of that address, and a sign-in or a new passkey is accepted only
/// from a page of exactly that origin, never from a frame of another site. The person must be verified by their device
/// (PIN, fingerprint, face), since a passkey replaces both the password and the code; the passkey must be stored with the
/// account's identifier, since the sign-in asks for no address. No attestation is asked for: the cabinet does not choose
/// devices.
/// </summary>
/// <remarks>Changing the host of the address makes every passkey useless: the browsers offer them for the former host.</remarks>
/// <param name="email">The settings with the public address.</param>
internal sealed class PasskeySettings(IOptions<EmailOptions> email) : IConfigureOptions<IdentityPasskeyOptions>
{
    /// <summary>
    /// How long the browser waits for the person and their device.
    /// </summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(4);

    /// <inheritdoc />
    public void Configure(IdentityPasskeyOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var site = new Uri(email.Value.SiteUrl, UriKind.Absolute);
        var origin = OriginOf(site);
        options.ServerDomain = site.IdnHost;
        options.AuthenticatorTimeout = Timeout;
        options.UserVerificationRequirement = "required";
        options.ResidentKeyRequirement = "required";
        options.AttestationConveyancePreference = "none";
        options.ValidateOrigin = context => ValueTask.FromResult(
            !context.CrossOrigin && string.Equals(context.Origin, origin, StringComparison.Ordinal));
    }

    /// <summary>
    /// The origin of an address as browsers write it: the scheme, the host in ASCII and the port unless it is the
    /// scheme's own.
    /// </summary>
    /// <param name="site">The address.</param>
    /// <returns>The origin.</returns>
    private static string OriginOf(Uri site)
        => site.IsDefaultPort ? $"{site.Scheme}://{site.IdnHost}" : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{site.Scheme}://{site.IdnHost}:{site.Port}");
}
