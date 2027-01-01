using System.Xml;

namespace ODC.Modules.Identity.Auth.Saml.Services;

/// <summary>
/// The outcome of the check of a signature.
/// </summary>
/// <param name="Element">The signed element, read again from the very bytes the signature covers, or <see langword="null"/>
/// when the signature was refused.</param>
/// <param name="Problem">Why it was refused: a constant of the code for the log.</param>
internal sealed record SamlSigned(XmlElement? Element, string? Problem);
