using ODC.Modules.Documents.Resolutions.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Resolutions.Queries.GetDocumentResolutions;

/// <summary>
/// The resolutions of a document, as the user sees them.
/// </summary>
/// <param name="DocumentId">The document.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record GetDocumentResolutionsQuery(Guid DocumentId) : IQuery<Result<DocumentResolutionsDto>>;
