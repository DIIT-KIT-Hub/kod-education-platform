namespace ODC.Modules.Documents.Packs.Domain;

/// <summary>
/// The base route of a pack: every step is addressed to a position, never to a person.
/// </summary>
/// <param name="Name">The name in Ukrainian, as it is stored.</param>
/// <param name="Steps">The steps, a stage each.</param>
public sealed record DocumentPackRoute(string Name, IReadOnlyList<DocumentPackStep> Steps);
