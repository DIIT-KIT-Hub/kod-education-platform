using System.Net.Mime;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Net.Http.Headers;
using ODC.Platform.Security;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Endpoints;

/// <summary>
/// Turns handler results into HTTP answers: success as 200/204/file, an error as RFC 9457 problem details with the
/// stable <c>code</c> the client switches on.
/// </summary>
public static class ResultHttpExtensions
{
    /// <summary>
    /// Builds the problem details answer of an error (status from its type, <c>title</c> and <c>code</c> = its code).
    /// </summary>
    /// <param name="error">The error.</param>
    /// <returns>The problem answer.</returns>
    public static ProblemHttpResult ToProblem(this Error error)
    {
        ArgumentNullException.ThrowIfNull(error);

        var status = error.Type switch
        {
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.TooManyRequests => StatusCodes.Status429TooManyRequests,
            ErrorType.Unavailable => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status400BadRequest,
        };

        var members = new Dictionary<string, object?> { ["code"] = error.Code };
        if (error.RetryAfter is { } after)
        {
            members[RetryAfter.Member] = after;
        }

        return TypedResults.Problem(
            detail: error.Message,
            statusCode: status,
            title: error.Code,
            extensions: members);
    }

    /// <summary>
    /// 200 with the value, or the problem.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="result">The result.</param>
    /// <returns>The answer.</returns>
    public static Results<Ok<T>, ProblemHttpResult> ToOk<T>(this Result<T> result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error.ToProblem();
    }

    /// <summary>
    /// 201 with the new identifier and its address, or the problem.
    /// </summary>
    /// <param name="result">The result with the new identifier.</param>
    /// <param name="location">Builds the address of the created record from its identifier.</param>
    /// <returns>The answer.</returns>
    public static Results<Created<CreatedIdDto>, ProblemHttpResult> ToCreated(this Result<Guid> result, Func<Guid, string> location)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(location);
        return result.IsSuccess ? TypedResults.Created(location(result.Value), new CreatedIdDto(result.Value)) : result.Error.ToProblem();
    }

    /// <summary>
    /// 204, or the problem.
    /// </summary>
    /// <param name="result">The result.</param>
    /// <returns>The answer.</returns>
    public static Results<NoContent, ProblemHttpResult> ToNoContent(this Result result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.IsSuccess ? TypedResults.NoContent() : result.Error.ToProblem();
    }

    /// <summary>
    /// The file as a download (range requests allowed), or the problem.
    /// </summary>
    /// <param name="result">The result.</param>
    /// <returns>The answer.</returns>
    public static Results<FileStreamHttpResult, ProblemHttpResult> ToFile(this Result<DownloadableFile> result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.IsSuccess
            ? TypedResults.File(result.Value.Content, result.Value.ContentType, result.Value.FileName, enableRangeProcessing: true)
            : result.Error.ToProblem();
    }

    /// <summary>
    /// A file the cabinet made to be printed: shown by the browser, or downloaded.
    /// </summary>
    /// <param name="result">The result.</param>
    /// <param name="response">The response, whose header names a file that is shown.</param>
    /// <param name="inline">Whether the browser shows the file instead of saving it.</param>
    /// <returns>The answer.</returns>
    public static Results<FileStreamHttpResult, ProblemHttpResult> ToPrintedFile(this Result<DownloadableFile> result, HttpResponse response, bool inline)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(response);
        if (!inline || !result.IsSuccess)
        {
            return result.ToFile();
        }

        // The framework calls a file with a name an attachment, so the header of a shown one is written here.
        var disposition = new ContentDispositionHeaderValue("inline");
        disposition.SetHttpFileName(result.Value.FileName);
        response.Headers.ContentDisposition = disposition.ToString();
        return TypedResults.File(result.Value.Content, result.Value.ContentType);
    }

    /// <summary>
    /// A file of a conversation as a download. A photo (they are all AVIF) is kept by the browser, which asks for it again
    /// every time: the access is checked before the entity tag is compared, and an unchanged photo is answered 304
    /// (audit OBJ-08). Any other file is not kept at all.
    /// </summary>
    /// <param name="result">The result.</param>
    /// <param name="response">The response whose cache policy is set.</param>
    /// <param name="attachmentId">The file, whose content never changes.</param>
    /// <param name="thumbnail">Whether the thumbnail is served.</param>
    /// <returns>The answer.</returns>
    public static Results<FileStreamHttpResult, ProblemHttpResult> ToRevalidatedPhoto(this Result<DownloadableFile> result, HttpResponse response, Guid attachmentId, bool thumbnail)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(response);
        if (!result.IsSuccess || result.Value.ContentType != MediaTypeNames.Image.Avif)
        {
            return result.ToFile();
        }

        response.Headers.CacheControl = CachePolicies.PrivateRevalidated;
        var tag = new EntityTagHeaderValue($"\"{attachmentId:N}{(thumbnail ? "t" : "m")}\"");
        return TypedResults.File(result.Value.Content, result.Value.ContentType, result.Value.FileName, entityTag: tag, enableRangeProcessing: true);
    }
}
