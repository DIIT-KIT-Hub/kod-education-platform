using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;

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
    /// Exports the directory, a row for each contact. A longer list than a file takes at once (10 000
    /// rows, 2 000 of a PDF) answers 400 <c>export_too_large</c>, or, when the request allows it with
    /// <c>Prefer: respond-async</c>, 202 with the job that makes the file.
    /// </summary>
    /// <param name="desk">Answers with the file or its job.</param>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="search">A part of a name or of the public code.</param>
    /// <param name="kind">The kind filter.</param>
    /// <param name="isActive">The state filter.</param>
    /// <param name="format">The file format.</param>
    /// <returns>The file, or the job that makes it.</returns>
    private static Task<Results<FileStreamHttpResult, Accepted<JobDto>, ProblemHttpResult>> HandleAsync(
        IReportDesk desk,
        HttpContext context,
        CancellationToken cancellationToken,
        string? search = null,
        CounterpartyKind? kind = null,
        bool? isActive = null,
        ReportFormat format = ReportFormat.Csv)
        => desk.AnswerAsync(new ExportCounterpartiesQuery(search, kind, isActive, format), context, cancellationToken);
}
