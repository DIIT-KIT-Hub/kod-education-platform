using ODC.Modules.People.Users.Dtos;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Users.Queries.ExportUsers;

/// <summary>
/// The request.
/// </summary>
/// <param name="Filter">The grid filters.</param>
/// <param name="Format">The file format.</param>
/// <param name="TaxNumber">
/// The exact taxpayer number (РНОКПП) the accounts hold, confirmed or not, or <see langword="null"/>: only a platform
/// administrator searches by it (review R2-V03).
/// </param>
[RequirePermission(Permissions.Users.Export)]
public sealed record ExportUsersQuery(UserFilterDto Filter, ReportFormat Format, string? TaxNumber = null) : IQuery<Result<DownloadableFile>>;
