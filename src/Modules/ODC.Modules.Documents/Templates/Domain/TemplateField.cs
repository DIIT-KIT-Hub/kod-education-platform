namespace ODC.Modules.Documents.Templates.Domain;

/// <summary>
/// A place a template may hold: <c>{{key}}</c>.
/// </summary>
/// <param name="Key">The key, written between double braces.</param>
/// <param name="Label">What is put there, in the language of the interface.</param>
public sealed record TemplateField(string Key, string Label);
