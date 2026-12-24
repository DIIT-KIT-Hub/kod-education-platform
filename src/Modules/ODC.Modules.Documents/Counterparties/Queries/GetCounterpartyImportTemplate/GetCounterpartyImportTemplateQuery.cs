using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Counterparties.Queries.GetCounterpartyImportTemplate;

/// <summary>
/// The workbook to fill in for an import of counterparties, with sample rows.
/// </summary>
[RequirePermission(Permissions.Counterparties.Manage)]
public sealed record GetCounterpartyImportTemplateQuery : IQuery<Result<DownloadableFile>>;
