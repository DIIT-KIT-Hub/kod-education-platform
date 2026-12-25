namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// Where a document comes from.
/// </summary>
public enum DocumentOrigin
{
    /// <summary>It was made in the cabinet: only its route signs it.</summary>
    Created = 0,

    /// <summary>It was brought in with signatures made elsewhere: it has no route and is never signed here.</summary>
    Imported = 1,
}
