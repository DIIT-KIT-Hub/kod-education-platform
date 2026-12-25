using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Seals.Queries.ExportSealUses;

/// <summary>
/// Writes the journal of the uses of the seal to a file.
/// </summary>
/// <param name="Format">The format.</param>
/// <param name="From">The first Kyiv day.</param>
/// <param name="To">The last Kyiv day (inclusive).</param>
/// <param name="UserId">Only the uses of this person.</param>
[RequirePermission(Permissions.Documents.Seal, Permissions.Audit.View)]
public sealed record ExportSealUsesQuery(RegisterFormat Format, DateOnly? From, DateOnly? To, Guid? UserId) : IQuery<Result<DownloadableFile>>;
