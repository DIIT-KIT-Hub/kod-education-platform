namespace ODC.Processing.Core.Protocol;

/// <summary>
/// Why the service gives no result, as it says in the header <see cref="ProcessingHeaders.Outcome"/>.
/// </summary>
public static class ProcessingOutcomes
{
    /// <summary>
    /// The upload is no image of an accepted format, or no readable PDF where one may be sent (422).
    /// </summary>
    public const string NotAnImage = "not-an-image";

    /// <summary>
    /// The image has too many pixels, or the upload took too long (422).
    /// </summary>
    public const string TooComplex = "too-complex";

    /// <summary>
    /// The program gave no result (422).
    /// </summary>
    public const string Failed = "failed";

    /// <summary>
    /// The upload is no table of its kind, or a damaged one (422).
    /// </summary>
    public const string NotATable = "not-a-table";

    /// <summary>
    /// The table holds or unpacks into too much, or took too long (422).
    /// </summary>
    public const string TableTooLarge = "table-too-large";

    /// <summary>
    /// A cell of the table lies beyond the rows and columns asked for (422).
    /// </summary>
    public const string TableTooWide = "table-too-wide";

    /// <summary>
    /// The table has more lines than asked for (422).
    /// </summary>
    public const string TooManyRows = "too-many-rows";

    /// <summary>
    /// A cell holds a formula, which <see cref="ProcessingHeaders.Cell"/> names (422).
    /// </summary>
    public const string Formula = "formula";

    /// <summary>
    /// The sheet to read is hidden and holds data (422).
    /// </summary>
    public const string HiddenSheet = "hidden-sheet";

    /// <summary>
    /// A hidden row or column holds data (422).
    /// </summary>
    public const string HiddenCells = "hidden-cells";

    /// <summary>
    /// The lane is full, or the program is not ready (503 with <c>Retry-After</c>): the same upload may be sent later.
    /// </summary>
    public const string Busy = "busy";
}
