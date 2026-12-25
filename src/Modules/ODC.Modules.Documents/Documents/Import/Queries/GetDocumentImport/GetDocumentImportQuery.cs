using ODC.Modules.Documents.Documents.Import.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Import.Queries.GetDocumentImport;

/// <summary>
/// How a document signed elsewhere came into the cabinet, with its signatures.
/// </summary>
/// <param name="Id">The document or its annex.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record GetDocumentImportQuery(Guid Id) : IQuery<Result<DocumentImportDto>>;
