namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// A kind of jobs: what an export or an import of a module is called and how it is run. Kinds are registered by the modules
/// (<see cref="JobServiceCollectionExtensions"/>) and are the only things a job may do.
/// </summary>
/// <param name="name">The name (for example <c>people.users</c>); it never changes.</param>
/// <param name="version">The version of what the parameters mean.</param>
/// <param name="direction">Whether a file is made or read.</param>
internal abstract class JobKind(string name, int version, JobDirection direction)
{
    /// <summary>
    /// Gets the name.
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// Gets the version: a job ordered by another one is not run.
    /// </summary>
    public int Version { get; } = version;

    /// <summary>
    /// Gets whether a file is made or read.
    /// </summary>
    public JobDirection Direction { get; } = direction;

    /// <summary>
    /// Gets the query or the import it runs.
    /// </summary>
    public abstract Type Target { get; }
}
