using ODC.Processing.Core.Workbooks;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Spreadsheets;

/// <summary>
/// The refusals of uploaded tables in the words shown to the person: the same whichever process read the file.
/// </summary>
internal static class TableErrors
{
    /// <summary>
    /// The error code of a file that brings its reader down or takes it longer than it may.
    /// </summary>
    public const string TooComplexCode = "file_too_complex";

    /// <summary>
    /// The refusal of a table.
    /// </summary>
    /// <param name="outcome">What became of it.</param>
    /// <param name="format">How it is written.</param>
    /// <param name="maxRows">The most rows asked for (the header included).</param>
    /// <param name="maxColumns">The most columns asked for.</param>
    /// <returns>The error.</returns>
    public static Error Of(TableOutcome outcome, TableFormat format, int maxRows, int maxColumns)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        return Error.Validation(outcome.Verdict switch
        {
            TableVerdict.TooLarge when format == TableFormat.Csv => Texts.T("У файлі CSV забагато даних. Розділіть його на кілька файлів."),
            TableVerdict.TooLarge => Texts.T("У файлі Excel забагато даних. Розділіть його на кілька файлів."),
            TableVerdict.TooWide => Texts.T("Аркуш завеликий: дозволено до {0} рядків і {1} стовпців (перевірте, чи немає даних у далеких клітинках).", maxRows, maxColumns),
            TableVerdict.TooManyRows => Texts.T("Файл містить більше {0} рядків.", maxRows - 1),
            TableVerdict.Formula when outcome.Cell is { } cell => Texts.T("Клітинка {0} містить формулу. Збережіть файл зі значеннями замість формул і спробуйте ще раз.", cell),
            TableVerdict.HiddenSheet => Texts.T("Перший аркуш файлу прихований. Покажіть його або видаліть і спробуйте ще раз."),
            TableVerdict.HiddenCells => Texts.T("Файл містить приховані рядки або стовпці. Покажіть їх або видаліть і спробуйте ще раз."),
            _ when format == TableFormat.Csv => Texts.T("Не вдалося прочитати файл CSV. Збережіть його в кодуванні UTF-8 і спробуйте ще раз."),
            _ => Texts.T("Не вдалося прочитати файл XLSX. Переконайтеся, що це коректна книга Excel."),
        });
    }

    /// <summary>
    /// The refusal of a file its reader could not finish with, twice.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error TooComplex()
        => Error.Validation(Texts.T("Файл занадто складний для обробки. Скопіюйте дані в нову книгу Excel або збережіть їх у форматі CSV і спробуйте ще раз."), TooComplexCode);

    /// <summary>
    /// Too many tables are being read now: 503, to be tried again.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Busy()
        => new("import_busy", Texts.T("Сервер зараз читає інші файли імпорту. Спробуйте ще раз за хвилину."), ErrorType.Unavailable);
}
