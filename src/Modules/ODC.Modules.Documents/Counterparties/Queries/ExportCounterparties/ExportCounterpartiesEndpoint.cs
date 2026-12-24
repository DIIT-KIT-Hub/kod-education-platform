using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Counterparties.Queries.ExportCounterparties;

/// <summary>
/// <c>GET /api/v1/counterparties/export</c>.
/// </summary>
internal sealed class ExportCounterpartiesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("export", HandleAsync)
            .RequirePermission(Permissions.Counterparties.Manage)
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads);

    /// <summary>
    /// Exports the directory as CSV, a row for each contact (at most 10 000 counterparties; more answers 400
    /// <c>export_too_large</c>).
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="search">A part of a name or of the public code.</param>
    /// <param name="kind">The kind filter.</param>
    /// <param name="isActive">The state filter.</param>
    /// <returns>The file.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(
        IRequestHandler<ExportCounterpartiesQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken,
        string? search = null,
        CounterpartyKind? kind = null,
        bool? isActive = null)
        => (await handler.HandleAsync(new ExportCounterpartiesQuery(search, kind, isActive), cancellationToken)).ToFile();
}
