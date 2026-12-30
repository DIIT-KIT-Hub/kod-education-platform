using ODC.Platform.Infrastructure.Jobs;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Platform.UnitTests.Support;

/// <summary>
/// An import of the tests: it reads its file and answers as the test's <see cref="JobScript"/> says.
/// </summary>
/// <param name="script">What the test told the jobs to do.</param>
/// <param name="services">The services of the unit of work.</param>
internal class ScriptedImport(JobScript script, IServiceProvider services) : IImportJob
{
    /// <inheritdoc/>
    public string Permission => Permissions.Users.Import;

    /// <inheritdoc/>
    public virtual bool RequiresStepUp => false;

    /// <inheritdoc/>
    public long MaxSize => 1024 * 1024;

    /// <inheritdoc/>
    public IReadOnlyCollection<string> Extensions { get; } = [".csv"];

    /// <inheritdoc/>
    public async Task<Result<ImportOutcome>> RunAsync(ImportInput input, bool apply, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        using var reader = new StreamReader(input.Content, leaveOpen: true);
        script.Imports.Add((apply, await reader.ReadToEndAsync(cancellationToken)));
        return await script.Import(services, apply, cancellationToken);
    }
}
