namespace ODC.Modules.Documents.Templates.Queries.ListDocumentTemplates;

/// <summary>
/// A template an author may choose.
/// </summary>
/// <param name="Id">The template.</param>
/// <param name="Name">The name.</param>
/// <param name="DocumentTypeId">The type of documents made from it.</param>
/// <param name="TypeName">The name of that type.</param>
/// <param name="Fields">The places its file holds, in their order there.</param>
public sealed record DocumentTemplateOptionDto(Guid Id, string Name, Guid DocumentTypeId, string TypeName, IReadOnlyList<TemplateOptionFieldDto> Fields);
