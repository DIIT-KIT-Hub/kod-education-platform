using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Templates.Queries.ListManagedDocumentTemplates;

/// <summary>
/// Every template of a type with what its file holds, for whoever keeps the types.
/// </summary>
/// <param name="TypeId">The type.</param>
[RequirePermission(Permissions.Documents.ManageTypes)]
public sealed record ListManagedDocumentTemplatesQuery(Guid TypeId) : IQuery<IReadOnlyList<DocumentTemplateDto>>;
