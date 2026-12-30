namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// What the values of a column are: it decides how a cell is written, aligned and how wide the column is.
/// </summary>
public enum ReportColumnKind
{
    /// <summary>
    /// A text (<see cref="string"/>).
    /// </summary>
    Text,

    /// <summary>
    /// A number of a document, a code or a phone (<see cref="string"/>): never read as a number, never broken in two lines
    /// when it fits.
    /// </summary>
    Code,

    /// <summary>
    /// A whole number (<see cref="int"/>, <see cref="long"/>).
    /// </summary>
    Number,

    /// <summary>
    /// An amount with two decimals (<see cref="decimal"/>).
    /// </summary>
    Money,

    /// <summary>
    /// A day (<see cref="DateOnly"/>).
    /// </summary>
    Day,

    /// <summary>
    /// A moment (<see cref="DateTimeOffset"/>), shown in Kyiv time.
    /// </summary>
    Moment,
}
