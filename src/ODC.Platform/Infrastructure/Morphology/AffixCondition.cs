namespace ODC.Platform.Infrastructure.Morphology;

/// <summary>
/// What the end of a stem must be for an affix rule to apply: a run of letters, each of them a letter itself, one of a set
/// (<c>[аеи]</c>), none of a set (<c>[^аеи]</c>) or any (<c>.</c>). It is read once and compared letter by letter: the
/// dictionary has thousands of conditions, and a regular expression for each would cost more than the dictionary itself.
/// </summary>
internal sealed class AffixCondition
{
    /// <summary>
    /// The condition every stem meets.
    /// </summary>
    private static readonly AffixCondition Always = new([]);

    /// <summary>
    /// The places of the run, from its first letter to the last.
    /// </summary>
    private readonly Place[] _places;

    /// <summary>
    /// Initializes a new instance of the <see cref="AffixCondition"/> class.
    /// </summary>
    /// <param name="places">The places of the run.</param>
    private AffixCondition(Place[] places) => _places = places;

    /// <summary>
    /// Reads a condition.
    /// </summary>
    /// <param name="pattern">The condition as the dictionary writes it.</param>
    /// <returns>The condition, or <see langword="null"/> when a set of it has no end.</returns>
    public static AffixCondition? Parse(string pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        if (pattern == ".")
        {
            return Always;
        }

        var places = new List<Place>();
        var at = 0;
        while (at < pattern.Length)
        {
            if (pattern[at] != '[')
            {
                // Any letter is one that is not in an empty set.
                places.Add(pattern[at] == '.' ? new Place(string.Empty, IsExcluded: true) : new Place(pattern[at].ToString(), IsExcluded: false));
                at++;
                continue;
            }

            var end = pattern.IndexOf(']', at);
            if (end < 0)
            {
                return null;
            }

            var isExcluded = pattern[at + 1] == '^';
            places.Add(new Place(pattern[(isExcluded ? at + 2 : at + 1)..end], isExcluded));
            at = end + 1;
        }

        return new AffixCondition([.. places]);
    }

    /// <summary>
    /// Tells whether a stem ends as the condition asks.
    /// </summary>
    /// <param name="stem">The stem.</param>
    /// <returns>Whether it does.</returns>
    public bool Matches(ReadOnlySpan<char> stem)
    {
        if (stem.Length < _places.Length)
        {
            return false;
        }

        var end = stem[^_places.Length..];
        for (var i = 0; i < _places.Length; i++)
        {
            if (_places[i].Letters.Contains(end[i], StringComparison.Ordinal) == _places[i].IsExcluded)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// One place of the run.
    /// </summary>
    /// <param name="Letters">The letters it names.</param>
    /// <param name="IsExcluded">Whether the letter must be none of them, else it must be one of them.</param>
    private readonly record struct Place(string Letters, bool IsExcluded);
}
