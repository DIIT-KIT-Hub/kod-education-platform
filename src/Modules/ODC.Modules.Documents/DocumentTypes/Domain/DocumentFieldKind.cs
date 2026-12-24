namespace ODC.Modules.Documents.DocumentTypes.Domain;

/// <summary>
/// What a field of a document type holds.
/// </summary>
public enum DocumentFieldKind
{
    /// <summary>One line of text.</summary>
    Text = 0,

    /// <summary>A text of several lines.</summary>
    Multiline = 1,

    /// <summary>A number (whole or decimal).</summary>
    Number = 2,

    /// <summary>A calendar day.</summary>
    Date = 3,

    /// <summary>One of the offered options.</summary>
    Choice = 4,

    /// <summary>Yes or no; a required one must be yes.</summary>
    Flag = 5,
}
