using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Import.Queries.DownloadImportContainer;

/// <summary>
/// The file an imported document came in, as it was received.
/// </summary>
/// <param name="Id">The document or its annex.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record DownloadImportContainerQuery(Guid Id) : IQuery<Result<DownloadableFile>>;
