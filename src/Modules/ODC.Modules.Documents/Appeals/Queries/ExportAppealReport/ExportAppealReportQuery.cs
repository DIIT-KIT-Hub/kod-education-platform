using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Queries.ExportAppealReport;

/// <summary>
/// Writes the report of a period into a file.
/// </summary>
/// <param name="Format">The format.</param>
/// <param name="From">The first Kyiv day of the registration.</param>
/// <param name="To">The last one.</param>
[RequirePermission(Permissions.Appeals.View, Permissions.Appeals.Manage)]
public sealed record ExportAppealReportQuery(RegisterFormat Format, DateOnly From, DateOnly To) : IQuery<Result<DownloadableFile>>;
