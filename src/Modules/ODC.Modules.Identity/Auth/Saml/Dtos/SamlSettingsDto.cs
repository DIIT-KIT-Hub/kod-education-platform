namespace ODC.Modules.Identity.Auth.Saml.Dtos;

/// <summary>
/// What a SAML 2.0 provider has besides.
/// </summary>
/// <param name="SsoUrl">The address the browser takes the request to.</param>
/// <param name="Certificates">The certificates whose keys may sign the provider's answers.</param>
/// <param name="SubjectAttribute">The attribute with the identifier of a person, or nothing for the persistent <c>NameID</c>.</param>
/// <param name="EmailAttribute">The attribute with the e-mail address, or nothing for the <c>NameID</c>.</param>
public sealed record SamlSettingsDto(string SsoUrl, IReadOnlyList<SamlCertificateDto> Certificates, string? SubjectAttribute, string? EmailAttribute);
