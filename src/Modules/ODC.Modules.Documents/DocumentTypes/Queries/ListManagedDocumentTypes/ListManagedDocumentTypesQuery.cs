using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.DocumentTypes.Queries.ListManagedDocumentTypes;

/// <summary>
/// Every type of documents with its numbering and how many documents have it, for whoever manages the types.
/// </summary>
[RequirePermission(Permissions.Documents.ManageTypes)]
public sealed record ListManagedDocumentTypesQuery : IQuery<IReadOnlyList<DocumentTypeDto>>;
