using ODC.Modules.Documents.Documents.Capture.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// Tells the type of a document by the weights of the signs found in its text. When two types are close neither is
/// preferred: both are proposed with what speaks for them.
/// </summary>
internal static class TypeClassifier
{
    /// <summary>
    /// The least score of a proposal.
    /// </summary>
    public const int LeastScore = 3;

    /// <summary>
    /// How far the first type has to be ahead of the second.
    /// </summary>
    public const int LeastLead = 2;

    /// <summary>
    /// How many types are proposed at most.
    /// </summary>
    public const int MaxTypes = 3;

    /// <summary>
    /// What a line that holds nothing but the name of a type says for it.
    /// </summary>
    private const int NameWeight = 3;

    /// <summary>
    /// Tells the type.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="types">The types it may have.</param>
    /// <returns>The type, or those equally likely; none when too little speaks for any.</returns>
    public static IReadOnlyList<ClassifiedType> Classify(CaptureText text, IEnumerable<KnownType> types)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(types);
        var titles = text.Lines.Where(static l => l.IsTitle).Select(static l => CaptureText.Normalize(l.Text.Trim(' ', '.', ':', '"', '«', '»'))).ToHashSet(StringComparer.Ordinal);
        var scores = types
            .Select(type => Score(text, titles, type))
            .Where(static s => s.Score >= LeastScore)
            .OrderByDescending(static s => s.Score)
            .ToList();
        if (scores.Count == 0)
        {
            return [];
        }

        var close = scores.Where(s => scores[0].Score - s.Score < LeastLead).Take(MaxTypes).ToList();
        var level = close.Count > 1 ? CaptureLevel.Possible : CaptureLevel.Check;
        return close.ConvertAll(s => new ClassifiedType(s.Id, level, s.Signs));
    }

    /// <summary>
    /// Whether the first lines of a text name a type.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="type">The type.</param>
    /// <returns>Whether they hold its name or a sign that counts there.</returns>
    public static bool NamesType(CaptureText text, KnownType type)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(type);
        return CaptureText.Holds(text.Title, CaptureText.Normalize(type.Name))
            || type.Signs.Any(s => s is { Place: TypeSignPlace.Title, Weight: > 0 } && CaptureText.Holds(text.Title, CaptureText.Normalize(s.Text)));
    }

    /// <summary>
    /// Counts what speaks for a type and against it; every sign counts once.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="titles">The first lines, normalized.</param>
    /// <param name="type">The type.</param>
    /// <returns>The type with its score and the signs that speak for it.</returns>
    private static (Guid Id, int Score, List<string> Signs) Score(CaptureText text, HashSet<string> titles, KnownType type)
    {
        var name = CaptureText.Normalize(type.Name);
        var score = 0;
        var signs = new List<string>();
        if (titles.Contains(name) || (type.Signs.Count == 0 && CaptureText.Holds(text.Title, name)))
        {
            score += NameWeight;
            signs.Add(type.Name);
        }

        foreach (var sign in type.Signs)
        {
            if (!CaptureText.Holds(sign.Place == TypeSignPlace.Title ? text.Title : text.All, CaptureText.Normalize(sign.Text)))
            {
                continue;
            }

            score += sign.Weight;
            if (sign.Weight > 0 && !signs.Contains(sign.Text, StringComparer.OrdinalIgnoreCase))
            {
                signs.Add(sign.Text);
            }
        }

        return (type.Id, score, signs);
    }
}
