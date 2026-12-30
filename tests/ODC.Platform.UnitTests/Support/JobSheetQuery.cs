using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Platform.UnitTests.Support;

/// <summary>
/// The export of the tests of the background jobs: a list that needs the permission to export people.
/// </summary>
/// <param name="Search">What is searched for.</param>
[RequirePermission(Permissions.Users.Export)]
internal sealed record JobSheetQuery(string? Search) : IQuery<Result<DownloadableFile>>;
