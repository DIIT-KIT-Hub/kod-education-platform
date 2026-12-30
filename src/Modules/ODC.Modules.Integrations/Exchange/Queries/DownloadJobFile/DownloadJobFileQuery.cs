using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Exchange.Queries.DownloadJobFile;

/// <summary>
/// The file one of the person's own exports made.
/// </summary>
/// <param name="Id">The job.</param>
[NoPermission("One's own jobs; the kind's permission is asked by the desk.")]
public sealed record DownloadJobFileQuery(Guid Id) : IQuery<Result<DownloadableFile>>;
