namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// Whose act a signature of a document is.
/// </summary>
public enum SignatureKind
{
    /// <summary>A person's own signature, made with a certificate issued to them.</summary>
    Signature = 0,

    /// <summary>The electronic seal of an organization, made with a certificate issued to the organization.</summary>
    Seal = 1,
}
