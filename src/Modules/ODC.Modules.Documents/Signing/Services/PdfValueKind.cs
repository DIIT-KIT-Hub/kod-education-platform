namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The kinds of objects of the PDF syntax (ISO 32000-2 §7.3).
/// </summary>
internal enum PdfValueKind
{
    /// <summary>The null object.</summary>
    Null,

    /// <summary>A boolean.</summary>
    Boolean,

    /// <summary>An integer or a real number.</summary>
    Number,

    /// <summary>A literal or hexadecimal string.</summary>
    String,

    /// <summary>A name, its <c>#xx</c> escapes decoded.</summary>
    Name,

    /// <summary>An array.</summary>
    Array,

    /// <summary>A dictionary.</summary>
    Dictionary,

    /// <summary>An indirect reference: <c>12 0 R</c>.</summary>
    Reference,
}
