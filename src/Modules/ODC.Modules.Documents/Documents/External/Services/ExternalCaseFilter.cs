using ODC.Platform.Endpoints;

namespace ODC.Modules.Documents.Documents.External.Services;

/// <summary>
/// Refuses a request whose invitation opens nothing now, before its endpoint runs: the addresses that only pass messages of
/// the signing library ask nothing themselves.
/// </summary>
/// <param name="proven">Whether only a person who proved who they are is let in.</param>
internal sealed class ExternalCaseFilter(bool proven) : IEndpointFilter
{
    /// <inheritdoc />
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var http = context.HttpContext;
        var found = await http.RequestServices.GetRequiredService<ExternalDesk>().FindAsync(proven, http.RequestAborted);
        return found.IsSuccess ? await next(context) : found.Error.ToProblem();
    }
}
