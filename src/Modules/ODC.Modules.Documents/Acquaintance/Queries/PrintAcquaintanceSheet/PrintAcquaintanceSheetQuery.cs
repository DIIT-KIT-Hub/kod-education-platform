using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Acquaintance.Queries.PrintAcquaintanceSheet;

/// <summary>
/// Prints the sheet of a round of acquaintance.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="RoundId">The round.</param>
/// <param name="UnitId">Only people of this unit.</param>
/// <param name="State">Only people in this state.</param>
[RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage, Permissions.Documents.Acquaint)]
public sealed record PrintAcquaintanceSheetQuery(Guid DocumentId, Guid RoundId, Guid? UnitId, AcquaintanceEntryState? State) : IQuery<Result<DownloadableFile>>;
