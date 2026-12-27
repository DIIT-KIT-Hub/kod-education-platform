using ODC.Modules.Documents.Documents.Capture.Domain;

namespace ODC.Modules.Documents.Documents.Capture.Services;

/// <summary>
/// What becomes of the values the rules found for one field.
/// </summary>
internal static class Findings
{
    /// <summary>
    /// How many values of one field are proposed.
    /// </summary>
    public const int MaxPerField = 3;

    /// <summary>
    /// Keeps each value once, the strongest first. Where only one value can be right and two are equally strong, neither is
    /// preferred: both are only possible.
    /// </summary>
    /// <param name="found">The values of one field.</param>
    /// <param name="isSingle">Whether only one can be right.</param>
    /// <returns>The values to propose, at most <see cref="MaxPerField"/>.</returns>
    public static IReadOnlyList<Finding> Settle(IEnumerable<Finding> found, bool isSingle = true)
    {
        ArgumentNullException.ThrowIfNull(found);
        var values = found
            .GroupBy(static f => f.Value, StringComparer.OrdinalIgnoreCase)
            .Select(static g =>
            {
                var best = g.OrderBy(static f => f.Level).ThenBy(static f => f.Rank).ThenBy(static f => f.Line.Index).First();
                return best with { Reasons = [.. best.Reasons.Concat(g.SelectMany(static f => f.Reasons)).Distinct()] };
            })
            .OrderBy(static f => f.Level)
            .ThenBy(static f => f.Rank)
            .ThenBy(static f => f.Line.Index)
            .ThenBy(static f => f.Start)
            .ToList();
        if (isSingle && values.Count > 1 && AreEqual(values[0], values[1]))
        {
            var first = values[0];
            values = values.ConvertAll(f => AreEqual(first, f) ? f with { Level = CaptureLevel.Possible, Reasons = [.. f.Reasons, CaptureReason.SeveralFound] } : f);
        }

        return [.. values.Take(MaxPerField)];
    }

    /// <summary>
    /// Marks what was found in a recognized text: it is never reliable.
    /// </summary>
    /// <param name="finding">The value.</param>
    /// <param name="highest">The highest level it may have.</param>
    /// <returns>The marked value.</returns>
    public static Finding Recognized(Finding finding, CaptureLevel highest)
    {
        ArgumentNullException.ThrowIfNull(finding);
        return finding with
        {
            Level = (CaptureLevel)Math.Max((int)finding.Level, (int)highest),
            Reasons = [.. finding.Reasons, CaptureReason.Recognized],
        };
    }

    /// <summary>
    /// Whether nothing tells which of two values is the stronger one.
    /// </summary>
    /// <param name="left">One value.</param>
    /// <param name="right">The other.</param>
    /// <returns>Whether they are equally strong.</returns>
    private static bool AreEqual(Finding left, Finding right) => left.Level == right.Level && left.Rank == right.Rank;
}
