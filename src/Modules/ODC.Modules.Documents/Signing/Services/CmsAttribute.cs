namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// An attribute of a CMS signer as the file encodes it (RFC 5652 §5.3).
/// </summary>
/// <param name="Encoded">The whole attribute.</param>
/// <param name="Oid">Its identifier.</param>
/// <param name="Type">The encoding of the identifier.</param>
/// <param name="Values">The encodings of its values.</param>
internal sealed record CmsAttribute(BerValue Encoded, string Oid, BerValue Type, IReadOnlyList<BerValue> Values);
