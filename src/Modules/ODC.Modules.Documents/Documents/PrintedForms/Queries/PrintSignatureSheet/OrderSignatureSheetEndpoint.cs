using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Documents.PrintedForms.Queries.PrintSignatureSheet;

/// <summary>
/// <c>POST /api/v1/documents/{id}/sheet.pdf</c>.
/// </summary>
internal sealed class OrderSignatureSheetEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/sheet.pdf", HandleAsync)
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads);

    /// <summary>
    /// Orders the sheet of signatures as a file. The background service makes it; the person finds it
    /// among their jobs.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="desk">Orders the file.</param>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>202 with the job that makes the file.</returns>
    private static Task<Results<Accepted<JobDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IReportDesk desk,
        HttpContext context,
        CancellationToken cancellationToken)
        => desk.OrderAsync(new PrintSignatureSheetQuery(id), context, cancellationToken);
}
