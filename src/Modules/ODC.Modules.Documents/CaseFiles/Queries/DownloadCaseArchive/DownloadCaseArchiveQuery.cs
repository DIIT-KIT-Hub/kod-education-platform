using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Queries.DownloadCaseArchive;

/// <summary>
/// The archive package of a closed or handed over case.
/// </summary>
/// <param name="Id">The case.</param>
[RequirePermission(Permissions.Documents.KeepCaseFiles)]
public sealed record DownloadCaseArchiveQuery(Guid Id) : IQuery<Result<CaseArchiveDownload>>;
