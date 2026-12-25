using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Acquaintance.Queries.DownloadAcquaintanceSignature;

/// <summary>
/// Reads the signature of an acknowledgement, which holds the statement too.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="RoundId">The round.</param>
/// <param name="EntryId">The person's place in it.</param>
[RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage, Permissions.Documents.Acquaint)]
public sealed record DownloadAcquaintanceSignatureQuery(Guid DocumentId, Guid RoundId, Guid EntryId) : IQuery<Result<DownloadableFile>>;
