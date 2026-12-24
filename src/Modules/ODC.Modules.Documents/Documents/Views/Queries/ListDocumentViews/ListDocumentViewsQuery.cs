using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Views.Queries.ListDocumentViews;

/// <summary>
/// Who opened a document: for its author and whoever manages it.
/// </summary>
/// <param name="Id">The document.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record ListDocumentViewsQuery(Guid Id) : IQuery<Result<DocumentViewsDto>>;
