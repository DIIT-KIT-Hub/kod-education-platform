using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Import.Queries.DownloadEuropeanEtsiReport;

/// <summary>
/// The ETSI validation report (XML) about an imported document, as the tool that knows the trusted lists of the EU wrote it.
/// </summary>
/// <param name="Id">The document or its annex.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record DownloadEuropeanEtsiReportQuery(Guid Id) : IQuery<Result<DownloadableFile>>;
