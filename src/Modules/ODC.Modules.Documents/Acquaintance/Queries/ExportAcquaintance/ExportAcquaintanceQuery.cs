using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Acquaintance.Queries.ExportAcquaintance;

/// <summary>
/// Writes the sheet of a round to a file.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="RoundId">The round.</param>
/// <param name="Format">The format.</param>
/// <param name="UnitId">Only people of this unit.</param>
/// <param name="State">Only people in this state.</param>
[RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage, Permissions.Documents.Acquaint)]
public sealed record ExportAcquaintanceQuery(Guid DocumentId, Guid RoundId, RegisterFormat Format, Guid? UnitId, AcquaintanceEntryState? State) : IQuery<Result<DownloadableFile>>;
