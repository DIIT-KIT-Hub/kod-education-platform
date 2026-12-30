using ODC.Processing.Core.Protocol;
using ODC.Processing.Core.Workbooks;
using ODC.Processing.Hosting;
using ODC.Processing.Options;

namespace ODC.Processing.Workbooks;

/// <summary>
/// <c>POST /v1/workbooks</c>: reads an uploaded table and answers its rows (<see cref="TableFrame"/>). A refused one is named by
/// the reason and, for a formula, by its cell: nothing else of the file leaves the service.
/// </summary>
internal static class WorkbooksEndpoint
{
    /// <summary>
    /// Handles a request. The body is read only once the table has its turn.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="lane">Reads the tables.</param>
    /// <param name="options">Who may send them.</param>
    /// <returns>A task.</returns>
    public static async Task HandleAsync(HttpContext context, WorkbookLane lane, WorkbookOptions options)
    {
        if (!options.Admits(RequestGate.ClientOf(context)))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        if (!Refusals.HasLength(context, ProcessingLimits.MaxTableBytes, out var length))
        {
            return;
        }

        var headers = context.Request.Headers;
        if (headers[ProcessingHeaders.TableKind] is not [{ } name] || TableRequest.KindOf(name) is not { } kind
            || headers[ProcessingHeaders.TableSize] is not [{ } size] || !TableRequest.TryParse(size, out var maxRows, out var maxColumns))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        var outcome = await lane.ReadAsync(context.Request.Body, length, kind, maxRows, maxColumns, context.RequestAborted);
        switch (outcome)
        {
            case null:
                Refusals.Busy(context.Response);
                break;
            case { Verdict: TableVerdict.Read, Table: { } table }:
                var frame = TableFrame.Write(table);
                context.Response.ContentType = TableFrame.ContentType;
                context.Response.ContentLength = frame.Length;
                await context.Response.Body.WriteAsync(frame, context.RequestAborted);
                break;
            default:
                Refusals.NoResult(context.Response, TableRequest.NameOf(outcome.Verdict));
                if (TableCheck.IsCell(outcome.Cell))
                {
                    context.Response.Headers[ProcessingHeaders.Cell] = outcome.Cell;
                }

                break;
        }
    }
}
