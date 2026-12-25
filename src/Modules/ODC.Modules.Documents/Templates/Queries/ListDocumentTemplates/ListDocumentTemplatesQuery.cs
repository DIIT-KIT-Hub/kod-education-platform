using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Templates.Queries.ListDocumentTemplates;

/// <summary>
/// The templates an author may make a document of a type from.
/// </summary>
/// <param name="TypeId">The type.</param>
[RequirePermission(Permissions.Documents.Create)]
public sealed record ListDocumentTemplatesQuery(Guid TypeId) : IQuery<IReadOnlyList<DocumentTemplateOptionDto>>;
