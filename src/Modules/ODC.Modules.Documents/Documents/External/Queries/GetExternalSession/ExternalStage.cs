namespace ODC.Modules.Documents.Documents.External.Queries.GetExternalSession;

/// <summary>
/// How far a person without an account got.
/// </summary>
public enum ExternalStage
{
    /// <summary>
    /// They entered the code and have to show their key.
    /// </summary>
    Identification = 0,

    /// <summary>
    /// They proved who they are and may see the document.
    /// </summary>
    Document = 1,
}
