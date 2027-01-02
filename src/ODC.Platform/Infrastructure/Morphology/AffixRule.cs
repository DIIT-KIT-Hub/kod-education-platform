namespace ODC.Platform.Infrastructure.Morphology;

/// <summary>
/// A rule of the dictionary: a stem with the flag gives one more form, with one ending taken off and another put on.
/// </summary>
/// <param name="flag">The flag of the stems the rule is for.</param>
/// <param name="strip">The ending taken off the stem (may be empty).</param>
/// <param name="add">The ending put on in its place (may be empty).</param>
/// <param name="condition">What the end of the stem must be.</param>
internal sealed class AffixRule(char flag, string strip, string add, AffixCondition condition)
{
    /// <summary>
    /// Gets the flag of the stems the rule is for.
    /// </summary>
    public char Flag { get; } = flag;

    /// <summary>
    /// Gets the ending taken off the stem.
    /// </summary>
    public string Strip { get; } = strip;

    /// <summary>
    /// Gets the ending put on in its place.
    /// </summary>
    public string Add { get; } = add;

    /// <summary>
    /// Tells whether the rule applies to a stem that has its flag.
    /// </summary>
    /// <param name="stem">The stem.</param>
    /// <returns>Whether it does.</returns>
    public bool Fits(ReadOnlySpan<char> stem) => stem.EndsWith(Strip, StringComparison.Ordinal) && condition.Matches(stem);

    /// <summary>
    /// Makes the form of a stem the rule applies to.
    /// </summary>
    /// <param name="stem">The stem.</param>
    /// <returns>The form.</returns>
    public string Apply(ReadOnlySpan<char> stem) => string.Concat(stem[..^Strip.Length], Add.AsSpan());
}
