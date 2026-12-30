namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// A kind of imports.
/// </summary>
/// <param name="name">The name.</param>
/// <param name="version">The version of the import's choices.</param>
/// <param name="target">The import (<see cref="IImportJob"/>).</param>
internal sealed class ImportJobKind(string name, int version, Type target) : JobKind(name, version, JobDirection.Import)
{
    /// <inheritdoc />
    public override Type Target => target;

    /// <summary>
    /// Creates the import in a scope.
    /// </summary>
    /// <param name="services">The services of the scope.</param>
    /// <returns>The import.</returns>
    public IImportJob Create(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return (IImportJob)services.GetRequiredService(target);
    }
}
