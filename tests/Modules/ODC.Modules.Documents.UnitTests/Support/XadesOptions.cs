using System.Security.Cryptography.X509Certificates;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// How <see cref="XadesFixture.Signature"/> writes a signature.
/// </summary>
internal sealed record XadesOptions
{
    /// <summary>
    /// Gets the identifier of the signature (its parts get identifiers made from it).
    /// </summary>
    public string Id { get; init; } = "S1";

    /// <summary>
    /// Gets the signing time of the signed properties (a minute ago by default).
    /// </summary>
    public DateTimeOffset SigningTime { get; init; } = DateTimeOffset.UtcNow.AddMinutes(-1);

    /// <summary>
    /// Gets a value indicating whether the files are inside the signature (objects) instead of beside it.
    /// </summary>
    public bool Enveloping { get; init; }

    /// <summary>
    /// Gets a value indicating whether the signature signs the XML document it is placed in (the one file is that
    /// document: a reference to it with the enveloped-signature transform; <see cref="XadesFixture.EnvelopedIn"/>).
    /// </summary>
    public bool Enveloped { get; init; }

    /// <summary>
    /// Gets a value indicating whether an object's reference decodes its text (the base64 transform) instead of
    /// canonicalizing it.
    /// </summary>
    public bool Base64 { get; init; }

    /// <summary>
    /// Gets a value indicating whether the URIs of the files are percent-encoded.
    /// </summary>
    public bool EscapeNames { get; init; }

    /// <summary>
    /// Gets a value indicating whether a reference covers the signed properties.
    /// </summary>
    public bool CoverProperties { get; init; } = true;

    /// <summary>
    /// Gets the certificate the signed properties name (the signer's by default).
    /// </summary>
    public X509Certificate2? NamedCertificate { get; init; }

    /// <summary>
    /// Gets the other certificates the key information carries.
    /// </summary>
    public IReadOnlyList<X509Certificate2> Carried { get; init; } = [];

    /// <summary>
    /// Gets the signature method written (by the key's kind when null).
    /// </summary>
    public string? Method { get; init; }

    /// <summary>
    /// Gets a value indicating whether the signature is written without its key information.
    /// </summary>
    public bool WithoutKeyInfo { get; init; }

    /// <summary>
    /// Gets the unsigned properties written after the signature time-stamp (XML with the prefixes <c>xades</c> and <c>ds</c>).
    /// </summary>
    public string Unsigned { get; init; } = string.Empty;

    /// <summary>
    /// Gets the objects written after all others, which no reference points at (XML with the prefix <c>ds</c>).
    /// </summary>
    public string MoreObjects { get; init; } = string.Empty;

    /// <summary>
    /// Gets what makes the signature time-stamp token of the canonical signature value, if any.
    /// </summary>
    public Func<byte[], byte[]>? Stamp { get; init; }
}
