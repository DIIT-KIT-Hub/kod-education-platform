using ODC.SharedKernel.Localization;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// Collects the facts of a file: a filter that was not chosen leaves none.
/// </summary>
public sealed class ReportFactList
{
    /// <summary>
    /// The facts so far.
    /// </summary>
    private readonly List<ReportFact> _items = [];

    /// <summary>
    /// Gets the facts in the order they were added.
    /// </summary>
    public IReadOnlyList<ReportFact> Items => _items;

    /// <summary>
    /// Adds a fact.
    /// </summary>
    /// <param name="name">What it is, in the language of the reader.</param>
    /// <param name="value">The value as text; without one nothing is added.</param>
    /// <returns>The list.</returns>
    public ReportFactList Add(string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            _items.Add(new ReportFact(name, value));
        }

        return this;
    }

    /// <summary>
    /// Adds a filter that is on or off.
    /// </summary>
    /// <param name="name">What it is, in the language of the reader.</param>
    /// <param name="value">Whether it is on; off, nothing is added.</param>
    /// <returns>The list.</returns>
    public ReportFactList AddFlag(string name, bool? value) => Add(name, value == true ? Texts.T("Так") : null);

    /// <summary>
    /// Adds a period of days.
    /// </summary>
    /// <param name="name">What happened within it, in the language of the reader.</param>
    /// <param name="from">The first day.</param>
    /// <param name="to">The last day (it belongs to the period).</param>
    /// <returns>The list.</returns>
    public ReportFactList AddPeriod(string name, DateOnly? from, DateOnly? to)
        => Add(name, (from, to) switch
        {
            ({ } first, { } last) => Texts.T("з {0} до {1}", ReportValues.Day(first), ReportValues.Day(last)),
            ({ } first, null) => Texts.T("з {0}", ReportValues.Day(first)),
            (null, { } last) => Texts.T("до {0}", ReportValues.Day(last)),
            _ => null,
        });

    /// <summary>
    /// Adds that the list was searched. What was searched for never stands in a file: it may be a name or a number somebody
    /// else has no business reading.
    /// </summary>
    /// <param name="text">The searched text.</param>
    /// <returns>The list.</returns>
    public ReportFactList AddSearch(string? text) => AddFlag(Texts.T("Пошук"), !string.IsNullOrWhiteSpace(text));
}
