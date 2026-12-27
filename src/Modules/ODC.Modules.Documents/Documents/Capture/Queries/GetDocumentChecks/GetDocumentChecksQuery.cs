using ODC.Modules.Documents.Documents.Capture.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Capture.Queries.GetDocumentChecks;

/// <summary>
/// Looks for the requisites of a document in its text and compares it with its contracts, for its author and whoever manages it.
/// </summary>
/// <param name="Id">The document.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record GetDocumentChecksQuery(Guid Id) : IQuery<Result<DocumentChecksDto>>;
