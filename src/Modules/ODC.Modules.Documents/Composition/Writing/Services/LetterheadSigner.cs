namespace ODC.Modules.Documents.Composition.Writing.Services;

/// <summary>
/// A person whose signature a document on a letterhead names.
/// </summary>
/// <param name="Position">The position.</param>
/// <param name="Name">The first name and the surname.</param>
internal sealed record LetterheadSigner(string Position, string Name);
