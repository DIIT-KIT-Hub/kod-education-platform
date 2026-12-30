using System.Collections.Frozen;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// The kinds of jobs the modules registered. An export and an import of the same data have the same name
/// (<c>people.users</c>), so a kind is found by its direction and name.
/// </summary>
internal sealed class JobKinds
{
    /// <summary>
    /// The kinds by their directions and names.
    /// </summary>
    private readonly FrozenDictionary<(JobDirection Direction, string Name), JobKind> _byName;

    /// <summary>
    /// The kinds by what they run.
    /// </summary>
    private readonly FrozenDictionary<Type, JobKind> _byTarget;

    /// <summary>
    /// Initializes a new instance of the <see cref="JobKinds"/> class.
    /// </summary>
    /// <param name="kinds">The registered kinds.</param>
    public JobKinds(IEnumerable<JobKind> kinds)
    {
        var all = kinds.ToList();
        _byName = all.ToFrozenDictionary(static k => (k.Direction, k.Name));
        _byTarget = all.ToFrozenDictionary(static k => k.Target);
    }

    /// <summary>
    /// The names of a direction: a worker takes only jobs it knows, and leaves the others to one of a newer version.
    /// </summary>
    /// <param name="direction">The direction.</param>
    /// <returns>The names.</returns>
    public string[] NamesOf(JobDirection direction) => [.. _byName.Keys.Where(k => k.Direction == direction).Select(static k => k.Name)];

    /// <summary>
    /// Finds a kind.
    /// </summary>
    /// <param name="direction">Its direction.</param>
    /// <param name="name">Its name.</param>
    /// <returns>The kind, or <see langword="null"/>.</returns>
    public JobKind? Find(JobDirection direction, string name) => _byName.GetValueOrDefault((direction, name));

    /// <summary>
    /// Finds the kind of a query.
    /// </summary>
    /// <param name="query">The type of the query.</param>
    /// <returns>The kind, or <see langword="null"/>.</returns>
    public ReportJobKind? FindReport(Type query) => _byTarget.GetValueOrDefault(query) as ReportJobKind;
}
