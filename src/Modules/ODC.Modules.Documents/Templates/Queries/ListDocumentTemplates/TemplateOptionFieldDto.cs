using ODC.Modules.Documents.Templates.Domain;

namespace ODC.Modules.Documents.Templates.Queries.ListDocumentTemplates;

/// <summary>
/// A place the file of a template holds.
/// </summary>
/// <param name="Key">The key, written as <c>{{key}}</c>. Of an own field of the type it is the key of that field.</param>
/// <param name="Label">What is put there.</param>
/// <param name="Source">Where the value comes from.</param>
public sealed record TemplateOptionFieldDto(string Key, string Label, TemplateFieldSource Source);
