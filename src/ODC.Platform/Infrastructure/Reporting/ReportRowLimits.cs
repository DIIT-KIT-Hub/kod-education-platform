using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// How many rows a file of a list takes in each format. A PDF is laid out page by page, so a person waits only for a short
/// one; a job takes as many rows in every format.
/// </summary>
public static class ReportRowLimits
{
    /// <summary>
    /// The most rows of a PDF made while the person waits.
    /// </summary>
    public const int InstantPdfRows = 2_000;

    /// <param name="limits">The limits of the unit of work.</param>
    extension(ReportLimits limits)
    {
        /// <summary>
        /// The most rows of a file: a handler reads one more to tell that there are too many, without counting them all.
        /// </summary>
        /// <param name="format">The format of the file.</param>
        /// <returns>The number of rows.</returns>
        public int RowsOf(ReportFormat format)
        {
            ArgumentNullException.ThrowIfNull(limits);
            return format == ReportFormat.Pdf && limits.MaxRows <= ReportLimits.InstantRows ? Math.Min(InstantPdfRows, limits.MaxRows) : limits.MaxRows;
        }
    }

    /// <summary>
    /// The refusal of a list longer than a file takes. A request that allows it is then answered with a job.
    /// </summary>
    /// <param name="max">The most rows of the file.</param>
    /// <returns>The error.</returns>
    public static Error TooLarge(int max)
        => Error.Validation(Texts.T("Знайдено понад {0} записів. Звузьте відбір, щоб експортувати їх частинами.", max), ReportLimits.TooLargeCode);
}
