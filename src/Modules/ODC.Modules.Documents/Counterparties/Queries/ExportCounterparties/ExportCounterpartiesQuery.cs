using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Counterparties.Queries.ExportCounterparties;

/// <summary>
/// The directory of counterparties as a file, with the codes and the contacts whole: only for whoever keeps it.
/// </summary>
/// <param name="Search">A part of a name or of the public code.</param>
/// <param name="Kind">The kind filter.</param>
/// <param name="IsActive">The state filter.</param>
[RequirePermission(Permissions.Counterparties.Manage)]
public sealed record ExportCounterpartiesQuery(string? Search, CounterpartyKind? Kind, bool? IsActive) : IQuery<Result<DownloadableFile>>;
