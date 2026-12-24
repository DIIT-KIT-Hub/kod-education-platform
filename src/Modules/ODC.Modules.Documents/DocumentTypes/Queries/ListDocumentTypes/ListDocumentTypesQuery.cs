using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.DocumentTypes.Queries.ListDocumentTypes;

/// <summary>
/// The types of documents, the inactive ones too (old documents have them). A guest gets the names of the types of the
/// documents they see and nothing else.
/// </summary>
[RequirePermission(Permissions.Documents.View)]
public sealed record ListDocumentTypesQuery : IQuery<IReadOnlyList<DocumentTypeOptionDto>>;
