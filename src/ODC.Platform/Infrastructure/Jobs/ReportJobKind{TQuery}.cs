using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// The export of one query.
/// </summary>
/// <typeparam name="TQuery">The query.</typeparam>
/// <param name="name">The name.</param>
/// <param name="version">The version of the query.</param>
/// <param name="format">The format of a file whose query names none.</param>
internal sealed class ReportJobKind<TQuery>(string name, int version, string format = "Pdf") : ReportJobKind(name, version, format)
    where TQuery : IQuery<Result<DownloadableFile>>
{
    /// <inheritdoc />
    public override Type Target => typeof(TQuery);

    /// <inheritdoc />
    public override Task<Result<DownloadableFile>> RunAsync(IServiceProvider services, string parameters, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        var query = JobJson.Read<TQuery>(parameters);
        return services.GetRequiredService<IRequestHandler<TQuery, Result<DownloadableFile>>>().HandleAsync(query, cancellationToken);
    }
}
