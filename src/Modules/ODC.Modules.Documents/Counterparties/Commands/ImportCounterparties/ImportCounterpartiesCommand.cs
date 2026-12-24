using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Counterparties.Commands.ImportCounterparties;

/// <summary>
/// Adds and updates counterparties from a workbook; nothing is saved when a row is wrong.
/// </summary>
/// <param name="File">The workbook (XLSX).</param>
/// <param name="DryRun">Whether the file is only checked.</param>
[RequirePermission(Permissions.Counterparties.Manage)]
public sealed record ImportCounterpartiesCommand(FileUpload File, bool DryRun) : ICommand<Result<CounterpartyImportReportDto>>;
