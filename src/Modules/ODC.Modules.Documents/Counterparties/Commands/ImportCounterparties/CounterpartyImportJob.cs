using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Counterparties.Commands.ImportCounterparties;

/// <summary>
/// The import of counterparties (kind <c>documents.counterparties</c>): the loading service gives the file, the command does
/// the rest.
/// </summary>
/// <param name="handler">The handler of the command, with its permission.</param>
internal sealed class CounterpartyImportJob(IRequestHandler<ImportCounterpartiesCommand, Result<CounterpartyImportReportDto>> handler) : IImportJob
{
    /// <summary>
    /// The kind of the import.
    /// </summary>
    public const string Kind = "documents.counterparties";

    /// <inheritdoc />
    public string Permission => Permissions.Counterparties.Manage;

    /// <inheritdoc />
    public bool RequiresStepUp => false;

    /// <inheritdoc />
    public long MaxSize => ImportCounterpartiesHandler.MaxImportSize;

    /// <inheritdoc />
    public IReadOnlyCollection<string> Extensions { get; } = [".xlsx"];

    /// <inheritdoc />
    public async Task<Result<ImportOutcome>> RunAsync(ImportInput input, bool apply, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var file = new FileUpload(input.Content, input.FileName, "application/octet-stream", input.Length);
        var result = await handler.HandleAsync(new ImportCounterpartiesCommand(file, DryRun: !apply), cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error;
        }

        var report = result.Value;
        return new ImportOutcome(
            report.TotalRows,
            report.ToCreate,
            report.ToUpdate,
            report.Unchanged,
            report.Applied,
            [.. report.Errors.Select(static e => new ImportProblem(e.Row, e.Name, e.Message))]);
    }
}
