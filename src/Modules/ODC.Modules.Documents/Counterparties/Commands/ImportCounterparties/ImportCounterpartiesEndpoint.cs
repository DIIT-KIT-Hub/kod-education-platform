using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Counterparties.Commands.ImportCounterparties;

/// <summary>
/// <c>POST /api/v1/counterparties/import</c>.
/// </summary>
internal sealed class ImportCounterpartiesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("import", HandleAsync)
            .RequirePermission(Permissions.Counterparties.Manage)
            .RequireRateLimiting(CounterpartyRateLimitPolicies.CounterpartyImports)
            .LimitRequestSize(ImportCounterpartiesHandler.MaxRequestSize);

    /// <summary>
    /// Imports counterparties. Nothing is saved when any row is wrong.
    /// </summary>
    /// <param name="file">The workbook (XLSX).</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="dryRun">Whether the file is only checked.</param>
    /// <returns>201 with the report when applied, 200 with the report otherwise.</returns>
    private static async Task<Results<Created<CounterpartyImportReportDto>, Ok<CounterpartyImportReportDto>, ProblemHttpResult>> HandleAsync(
        IFormFile file,
        IRequestHandler<ImportCounterpartiesCommand, Result<CounterpartyImportReportDto>> handler,
        CancellationToken cancellationToken,
        bool dryRun = false)
    {
        await using var content = file.OpenReadStream();
        var result = await handler.HandleAsync(new ImportCounterpartiesCommand(new FileUpload(content, file.FileName, file.ContentType, file.Length), dryRun), cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error.ToProblem();
        }

        return result.Value.Applied ? TypedResults.Created((string?)null, result.Value) : TypedResults.Ok(result.Value);
    }
}
