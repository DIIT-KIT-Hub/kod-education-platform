namespace ODC.Modules.Identity.Auth.Saml.Domain;

/// <summary>
/// What a SAML 2.0 provider has and the others do not.
/// </summary>
/// <param name="SsoUrl">The address the browser takes the request to (the HTTP-Redirect binding).</param>
/// <param name="Certificates">The certificates whose keys may sign the provider's answers, as base64 or PEM.</param>
/// <param name="SubjectAttribute">The attribute with the identifier of a person that never changes; without it the persistent
/// <c>NameID</c> is that identifier.</param>
/// <param name="EmailAttribute">The attribute with the e-mail address; without it the <c>NameID</c> of the format
/// <c>emailAddress</c> is the address.</param>
public sealed record SamlSettings(string? SsoUrl, IReadOnlyList<string> Certificates, string? SubjectAttribute, string? EmailAttribute)
{
    /// <summary>The most certificates of one provider: the one in use, the next one and a spare pair.</summary>
    public const int MaxCertificates = 4;

    /// <summary>The longest certificate as it is typed.</summary>
    public const int CertificateMaxLength = 8192;

    /// <summary>The longest text that keeps the certificates, a line each.</summary>
    public const int CertificatesMaxLength = MaxCertificates * (CertificateMaxLength + 1);

    /// <summary>The longest name of an attribute.</summary>
    public const int AttributeMaxLength = 256;
}
