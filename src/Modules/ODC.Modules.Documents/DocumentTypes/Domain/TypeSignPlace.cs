namespace ODC.Modules.Documents.DocumentTypes.Domain;

/// <summary>
/// Where in a file a sign of a type counts.
/// </summary>
public enum TypeSignPlace
{
    /// <summary>Only among the first lines, where the name of a document stands.</summary>
    Title = 1,

    /// <summary>Anywhere.</summary>
    Anywhere = 2,
}
