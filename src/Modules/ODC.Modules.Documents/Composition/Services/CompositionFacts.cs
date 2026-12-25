namespace ODC.Modules.Documents.Composition.Services;

/// <summary>
/// What a document tells of itself in the file made for it, always in Ukrainian: the language of its author's interface
/// changes nothing in an official document.
/// </summary>
/// <param name="Title">The title.</param>
/// <param name="Number">The registration number, empty while the document has none.</param>
/// <param name="Day">The Kyiv day of registration, none while the document waits for it.</param>
/// <param name="Organization">The organization of the document's unit.</param>
/// <param name="Values">The values of the places of a template by their keys.</param>
internal sealed record CompositionFacts(string Title, string Number, DateOnly? Day, string Organization, IReadOnlyDictionary<string, string> Values);
