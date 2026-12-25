using ODC.Modules.Documents.Resolutions.Domain;

namespace ODC.Modules.Documents.Resolutions.Services;

/// <summary>
/// The resolutions of one document as they stand under one another.
/// </summary>
/// <param name="resolutions">The resolutions with their people.</param>
internal sealed class ResolutionTree(IReadOnlyList<Resolution> resolutions)
{
    /// <summary>
    /// The resolutions by their identifiers.
    /// </summary>
    private readonly Dictionary<Guid, Resolution> _byId = resolutions.ToDictionary(static r => r.Id);

    /// <summary>
    /// The resolutions by the one they stand under.
    /// </summary>
    private readonly ILookup<Guid?, Resolution> _byParent = resolutions.OrderBy(static r => r.CreatedAt).ThenBy(static r => r.Id).ToLookup(static r => r.ParentId);

    /// <summary>
    /// Gets how many there are.
    /// </summary>
    public int Count => resolutions.Count;

    /// <summary>
    /// Finds a resolution.
    /// </summary>
    /// <param name="id">The resolution.</param>
    /// <returns>It, or <see langword="null"/>.</returns>
    public Resolution? Find(Guid? id) => id is { } known ? _byId.GetValueOrDefault(known) : null;

    /// <summary>
    /// Lists the resolutions in the order they are shown: each one with everything under it, the earliest first.
    /// </summary>
    /// <returns>The resolutions.</returns>
    public List<Resolution> InOrder() => Below(null);

    /// <summary>
    /// Lists the active resolutions right under one.
    /// </summary>
    /// <param name="resolution">The resolution.</param>
    /// <returns>Those under it that are not closed.</returns>
    public List<Resolution> OpenUnder(Resolution resolution) => [.. _byParent[resolution.Id].Where(static r => r.State == ResolutionState.Active)];

    /// <summary>
    /// Whether a person wrote the resolution or one above it.
    /// </summary>
    /// <param name="resolution">The resolution.</param>
    /// <param name="userId">The person.</param>
    /// <returns>Whether they did.</returns>
    public bool IsWrittenBy(Resolution resolution, Guid userId)
    {
        for (var current = resolution; current is not null; current = Find(current.ParentId))
        {
            if (current.AuthorId == userId)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Finds what somebody who does not read everything around the document reads of its resolutions: those that concern
    /// them, with everything under them.
    /// </summary>
    /// <param name="concerns">Whether a resolution concerns the person.</param>
    /// <returns>The identifiers.</returns>
    public HashSet<Guid> ReadableBy(Func<Resolution, bool> concerns)
    {
        HashSet<Guid> readable = [];
        foreach (var resolution in InOrder().Where(r => concerns(r) || (r.ParentId is { } parent && readable.Contains(parent))))
        {
            readable.Add(resolution.Id);
        }

        return readable;
    }

    /// <summary>
    /// Lists everything under a resolution, or the whole tree.
    /// </summary>
    /// <param name="parentId">The resolution, or <see langword="null"/>.</param>
    /// <returns>The resolutions.</returns>
    private List<Resolution> Below(Guid? parentId)
    {
        List<Resolution> found = [];
        foreach (var resolution in _byParent[parentId])
        {
            found.Add(resolution);
            found.AddRange(Below(resolution.Id));
        }

        return found;
    }
}
