using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// In which lane the export of this unit of work is made (scoped). A list of any length can be exported: the quick lane only
/// takes the short ones, so a register of a million rows keeps no colleague waiting. A longer list is put over to the large
/// lane by the refusal <see cref="TooLargeCode"/>, which the runner of the jobs takes and no person sees.
/// </summary>
public sealed class ReportLimits
{
    /// <summary>
    /// The error code of a list too long for the quick lane.
    /// </summary>
    public const string TooLargeCode = "export_too_large";

    /// <summary>
    /// The most rows of a file made in the quick lane.
    /// </summary>
    public const int QuickRows = 10_000;

    /// <summary>
    /// The most rows of a PDF made in the quick lane: it is laid out page by page.
    /// </summary>
    public const int QuickPdfRows = 2_000;

    /// <summary>
    /// Gets a value indicating whether this unit of work is in the large lane, where a list has no limit.
    /// </summary>
    public bool IsLarge { get; private set; }

    /// <summary>
    /// The refusal that puts an export over to the large lane.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error TooLarge() => Error.Validation(Texts.T("Перелік великий, тож його файл готується окремо від менших."), TooLargeCode);

    /// <summary>
    /// Puts this unit of work in the large lane.
    /// </summary>
    public void UseLargeLane() => IsLarge = true;

    /// <summary>
    /// How many rows a file takes in the lane of this unit of work.
    /// </summary>
    /// <param name="format">The format of the file.</param>
    /// <returns>The number, or <see langword="null"/> when there is no limit.</returns>
    public int? RowsOf(ReportFormat format)
    {
        if (IsLarge)
        {
            return null;
        }

        return format == ReportFormat.Pdf ? QuickPdfRows : QuickRows;
    }
}
