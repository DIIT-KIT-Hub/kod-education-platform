using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.PrintedForms.Queries.PrintSignatureSheet;

/// <summary>
/// Prints the sheet of signatures of a document: it goes with the paper copy.
/// </summary>
/// <param name="DocumentId">The document.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record PrintSignatureSheetQuery(Guid DocumentId) : IQuery<Result<DownloadableFile>>;
