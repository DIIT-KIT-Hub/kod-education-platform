namespace ODC.Modules.Identity.Auth.Saml.Services;

/// <summary>
/// A SAML provider whose sign-in is about to stop, or has stopped: none of its pinned certificates is in force long enough.
/// </summary>
/// <param name="Provider">The name of the provider.</param>
/// <param name="EndsAt">When the certificate that stays in force longest ends.</param>
internal sealed record SamlCertificateEnd(string Provider, DateTimeOffset EndsAt);
