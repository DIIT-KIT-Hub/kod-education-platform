namespace ODC.Modules.Documents.Registration.Domain;

/// <summary>
/// Where a document comes from and goes to, as records management tells documents apart.
/// </summary>
public enum DocumentFlow
{
    /// <summary>
    /// A document of the organization for itself.
    /// </summary>
    Internal = 0,

    /// <summary>
    /// A document received from a correspondent.
    /// </summary>
    Incoming = 1,

    /// <summary>
    /// A document of the organization addressed to a correspondent.
    /// </summary>
    Outgoing = 2,
}
