namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// The kinds of tokens in the content of a page and in a character map.
/// </summary>
internal enum PdfTokenKind
{
    /// <summary>The end of the data.</summary>
    End,

    /// <summary>A number.</summary>
    Number,

    /// <summary>A string, literal or hexadecimal.</summary>
    String,

    /// <summary>A name.</summary>
    Name,

    /// <summary>The beginning of an array.</summary>
    ArrayStart,

    /// <summary>The end of an array.</summary>
    ArrayEnd,

    /// <summary>The beginning or the end of a dictionary.</summary>
    Dictionary,

    /// <summary>An operator, or another word.</summary>
    Operator,
}
