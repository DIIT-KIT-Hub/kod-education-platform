using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// A kind of exports: a query that answers with a file.
/// </summary>
/// <param name="name">The name.</param>
/// <param name="version">The version of the query.</param>
/// <param name="format">The format of a file whose query names none.</param>
internal abstract class ReportJobKind(string name, int version, string format) : JobKind(name, version, JobDirection.Export)
{
    /// <summary>
    /// Gets the format of a file whose query names none: the sheet of one document is always a PDF.
    /// </summary>
    public string Format { get; } = format;

    /// <summary>
    /// Whether a person holds the permissions of the export now: the pipeline asks for them as the query runs, and the desk
    /// again before the file is given.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <returns>Whether they hold them.</returns>
    public bool Allows(ICurrentUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.IsAuthenticated && Array.TrueForAll(RequiredPermissions.Of(Target), group => group.Any(user.Has));
    }

    /// <summary>
    /// Sends the query through the pipeline.
    /// </summary>
    /// <param name="services">The services of the person's scope.</param>
    /// <param name="parameters">The query as it was kept.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file, or the refusal.</returns>
    /// <exception cref="System.Text.Json.JsonException">The query is not of this version.</exception>
    public abstract Task<Result<DownloadableFile>> RunAsync(IServiceProvider services, string parameters, CancellationToken cancellationToken);
}
