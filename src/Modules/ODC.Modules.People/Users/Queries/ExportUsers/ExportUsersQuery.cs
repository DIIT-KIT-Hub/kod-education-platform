using ODC.Modules.People.Users.Dtos;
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
[RequirePermission(Permissions.Users.Export)]
public sealed record ExportUsersQuery(UserFilterDto Filter, SpreadsheetFormat Format) : IQuery<Result<DownloadableFile>>;
