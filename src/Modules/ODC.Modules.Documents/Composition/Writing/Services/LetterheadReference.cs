namespace ODC.Modules.Documents.Composition.Writing.Services;

/// <summary>
/// The document a letter answers: «На № … від …».
/// </summary>
/// <param name="Number">Its number (empty: a ruled blank is left).</param>
/// <param name="Day">Its date as it is printed (empty: a ruled blank is left).</param>
internal sealed record LetterheadReference(string Number, string Day);
