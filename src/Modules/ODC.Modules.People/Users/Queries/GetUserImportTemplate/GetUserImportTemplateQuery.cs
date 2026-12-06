using ODC.Modules.People.Users.Dtos;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Users.Queries.GetUserImportTemplate;

/// <summary>
/// The request.
/// </summary>
/// <param name="Format">The file format.</param>
[RequirePermission(Permissions.Users.Import)]
public sealed record GetUserImportTemplateQuery(SpreadsheetFormat Format) : IQuery<Result<DownloadableFile>>;
