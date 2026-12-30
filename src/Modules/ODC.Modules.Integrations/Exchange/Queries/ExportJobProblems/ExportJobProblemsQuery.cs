using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Exchange.Queries.ExportJobProblems;

/// <summary>
/// What must be corrected in the file of one of the person's own imports, as a workbook.
/// </summary>
/// <param name="Id">The job.</param>
[NoPermission("One's own jobs; the kind's permission is asked by the desk.")]
public sealed record ExportJobProblemsQuery(Guid Id) : IQuery<Result<DownloadableFile>>;
