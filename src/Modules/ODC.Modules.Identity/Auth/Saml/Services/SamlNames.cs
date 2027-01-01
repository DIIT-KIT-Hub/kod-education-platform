namespace ODC.Modules.Identity.Auth.Saml.Services;

/// <summary>
/// The names of SAML 2.0 and of XML Signature the cabinet reads and writes.
/// </summary>
internal static class SamlNames
{
    /// <summary>The namespace of the messages.</summary>
    public const string Protocol = "urn:oasis:names:tc:SAML:2.0:protocol";

    /// <summary>The namespace of the assertions.</summary>
    public const string Assertion = "urn:oasis:names:tc:SAML:2.0:assertion";

    /// <summary>The namespace of the metadata.</summary>
    public const string Metadata = "urn:oasis:names:tc:SAML:2.0:metadata";

    /// <summary>The namespace of XML Signature.</summary>
    public const string Signature = "http://www.w3.org/2000/09/xmldsig#";

    /// <summary>The namespace of XML Encryption.</summary>
    public const string Encryption = "http://www.w3.org/2001/04/xmlenc#";

    /// <summary>The namespace of the namespace declarations.</summary>
    public const string Xmlns = "http://www.w3.org/2000/xmlns/";

    /// <summary>The exclusive canonicalization without comments, and the namespace of its parameters.</summary>
    public const string ExclusiveC14N = "http://www.w3.org/2001/10/xml-exc-c14n#";

    /// <summary>The transform that leaves the signature itself out.</summary>
    public const string EnvelopedSignature = "http://www.w3.org/2000/09/xmldsig#enveloped-signature";

    /// <summary>The binding of the request.</summary>
    public const string RedirectBinding = "urn:oasis:names:tc:SAML:2.0:bindings:HTTP-Redirect";

    /// <summary>The binding of the answer.</summary>
    public const string PostBinding = "urn:oasis:names:tc:SAML:2.0:bindings:HTTP-POST";

    /// <summary>The status of an answer that proves a person.</summary>
    public const string Success = "urn:oasis:names:tc:SAML:2.0:status:Success";

    /// <summary>The confirmation of whoever brings the assertion.</summary>
    public const string Bearer = "urn:oasis:names:tc:SAML:2.0:cm:bearer";

    /// <summary>The format of an identifier that never changes and is never given to another person.</summary>
    public const string PersistentNameId = "urn:oasis:names:tc:SAML:2.0:nameid-format:persistent";

    /// <summary>The format of an e-mail address.</summary>
    public const string EmailNameId = "urn:oasis:names:tc:SAML:1.1:nameid-format:emailAddress";

    /// <summary>The format of the name of a provider.</summary>
    public const string EntityNameId = "urn:oasis:names:tc:SAML:2.0:nameid-format:entity";

    /// <summary>The version of every message and assertion.</summary>
    public const string Version = "2.0";
}
