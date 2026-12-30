using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Exchange.Commands.OrderImport;

/// <summary>
/// <c>POST /api/v1/imports/{kind}</c> (multipart: <c>file</c> and, for a kind that has choices, <c>options[name]</c>).
/// </summary>
internal sealed class OrderImportEndpoint : IEndpoint
{
    /// <summary>
    /// The largest request: each kind has a limit of its own below it.
    /// </summary>
    private const long MaxRequestSize = 25 * 1024 * 1024;

    /// <summary>
    /// The most fields of the form.
    /// </summary>
    private const int MaxFormValues = 64;

    /// <summary>
    /// How the name of a choice begins.
    /// </summary>
    private const string OptionPrefix = "options[";

    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{kind}", HandleAsync)
            .RequireRateLimiting(IntegrationRateLimitPolicies.Exchange)
            .LimitRequestSize(MaxRequestSize)
            .WithFormOptions(valueCountLimit: MaxFormValues, multipartBodyLengthLimit: MaxRequestSize);

    /// <summary>
    /// Gives a file to be imported: it is checked in the background, and nothing is saved before the report was read and the
    /// import confirmed (403 <c>step_up_required</c> when the kind asks for a fresh confirmation, 409 <c>job_limit</c> with
    /// too many unfinished jobs).
    /// </summary>
    /// <param name="kind">What is imported (<c>people.users</c>).</param>
    /// <param name="file">The file.</param>
    /// <param name="requestKey">The key of the request: the same one answers with the job it ordered first.</param>
    /// <param name="context">The request.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>202 with the job and its address.</returns>
    private static async Task<Results<Accepted<JobDto>, ProblemHttpResult>> HandleAsync(
        string kind,
        IFormFile file,
        [FromHeader(Name = "Idempotency-Key")] Guid? requestKey,
        HttpContext context,
        IRequestHandler<OrderImportCommand, Result<JobDto>> handler,
        CancellationToken cancellationToken)
    {
        await using var content = file.OpenReadStream();
        var upload = new FileUpload(content, file.FileName, file.ContentType, file.Length);
        var result = await handler.HandleAsync(new OrderImportCommand(kind, upload, OptionsOf(context.Request.Form), requestKey), cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error.ToProblem();
        }

        return TypedResults.Accepted($"{ApiRoutes.Root}/jobs/{result.Value.Id}", result.Value);
    }

    /// <summary>
    /// The choices of the form: its fields called <c>options[name]</c>.
    /// </summary>
    /// <param name="form">The form.</param>
    /// <returns>The choices by their names.</returns>
    private static Dictionary<string, string> OptionsOf(IFormCollection form)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in form)
        {
            if (name.StartsWith(OptionPrefix, StringComparison.Ordinal) && name.EndsWith(']'))
            {
                options[name[OptionPrefix.Length..^1]] = value.ToString();
            }
        }

        return options;
    }
}
