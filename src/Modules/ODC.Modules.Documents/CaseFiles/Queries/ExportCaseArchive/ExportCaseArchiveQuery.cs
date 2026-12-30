using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Queries.ExportCaseArchive;

/// <summary>
/// The archive package of a closed or handed over case. A job makes it (<c>documents.case-archive</c>).
/// </summary>
/// <param name="Id">The case.</param>
[RequirePermission(Permissions.Documents.KeepCaseFiles)]
public sealed record ExportCaseArchiveQuery(Guid Id) : IQuery<Result<DownloadableFile>>;
