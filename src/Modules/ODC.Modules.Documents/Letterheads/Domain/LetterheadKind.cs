namespace ODC.Modules.Documents.Letterheads.Domain;

/// <summary>
/// What a letterhead is for (ДСТУ 4163:2020 knows the three).
/// </summary>
public enum LetterheadKind
{
    /// <summary>
    /// Any document but a letter: the type names its kind.
    /// </summary>
    General,

    /// <summary>
    /// Letters: with the reference data of the organization.
    /// </summary>
    Letter,

    /// <summary>
    /// One kind of document, whose name is printed on it: «НАКАЗ».
    /// </summary>
    Specific,
}
