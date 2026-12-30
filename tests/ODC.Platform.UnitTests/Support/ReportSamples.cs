using ODC.Platform.Infrastructure.Reporting;

namespace ODC.Platform.UnitTests.Support;

/// <summary>
/// The tables and sheets the tests of the report service write.
/// </summary>
internal static class ReportSamples
{
    /// <summary>
    /// The columns of a register of documents.
    /// </summary>
    private static readonly ReportColumn[] RegisterColumns =
    [
        new("Номер", ReportColumnKind.Code),
        new("Назва документа", Weight: 2),
        new("Вид"),
        new("Автор"),
        new("Сума, грн", ReportColumnKind.Money),
        new("Підписів", ReportColumnKind.Number),
        new("Строк", ReportColumnKind.Day),
        new("Створено", ReportColumnKind.Moment),
    ];

    /// <summary>
    /// A register of documents.
    /// </summary>
    /// <param name="count">How many rows it has.</param>
    /// <returns>The table.</returns>
    public static ReportTable Register(int count) => new(
        "Реєстр документів",
        RegisterColumns,
        [.. Enumerable.Range(1, count).Select(Row)],
        [new ReportFact("Період", "з 01.12.2026 до 29.12.2026"), new ReportFact("Стан", "Підписано"), new ReportFact("Підрозділ", "Відділ договірної роботи та супроводу закупівель")],
        "Реєстр містить лише документи, які бачить особа, що його сформувала.");

    /// <summary>
    /// The register as the documents export it: more columns than a page has room for.
    /// </summary>
    /// <param name="count">How many rows it has.</param>
    /// <returns>The table.</returns>
    public static ReportTable Wide(int count) => new(
        "Документи",
        [
            new("Номер", ReportColumnKind.Code),
            new("Назва", Weight: 2),
            new("Вид документа"),
            new("Статус"),
            new("Автор"),
            new("Підрозділ", IsDetail: true),
            new("Створено", ReportColumnKind.Moment),
            new("Надіслано на підписання", ReportColumnKind.Moment, IsDetail: true),
            new("Завершено", ReportColumnKind.Moment, IsDetail: true),
            new("Строк", ReportColumnKind.Moment),
            new("Учасники", Weight: 2),
            new("Поля", Weight: 2, IsDetail: true),
            new("Теги", IsDetail: true),
            new("Контрагенти", IsDetail: true),
            new("Додатків", ReportColumnKind.Number, IsDetail: true),
            new("Походження", IsDetail: true),
        ],
        [.. Enumerable.Range(1, count).Select(WideRow)],
        [new ReportFact("Розділ", "Усі доступні")]);

    /// <summary>
    /// The sheet of the signatures of a document.
    /// </summary>
    /// <param name="count">How many signatures it has.</param>
    /// <param name="mark">The word of a sheet out of force.</param>
    /// <returns>The sheet.</returns>
    public static ReportPaper Signatures(int count, string? mark = null) => new(
        "Аркуш підписів",
        "Договір про постачання обладнання для навчальних майстерень",
        [
            new ReportFacts([new ReportFact("Номер", "2026/000417"), new ReportFact("Дата", "24.12.2026"), new ReportFact("Файл", "dohovir.pdf, 1,2 МБ"), new ReportFact("Контрольна сума SHA-256", "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08")]),
            new ReportHeading("Підписи"),
            .. Enumerable.Range(1, count).Select(Signature),
            new ReportHeading("Перевірка"),
            new ReportCode("https://odc.test/verify/ORG-7K2M-9QXR-4TBN-W8HD-3FJC-6VPA", "Наведіть камеру на код, щоб перевірити документ на сторінці кабінету. Сторінка показує номер, контрольну суму файлу й підписи."),
            new ReportText("Аркуш не замінює підписаний файл: юридичну силу має файл із підписами.", IsMuted: true),
        ],
        mark);

    /// <summary>
    /// The template of an import.
    /// </summary>
    /// <returns>The table.</returns>
    public static ReportTable Template() => new(
        "Імпорт користувачів",
        [new ReportColumn("Прізвище"), new ReportColumn("Ім'я"), new ReportColumn("Електронна пошта"), new ReportColumn("Телефон", ReportColumnKind.Code), new ReportColumn("Дата початку", ReportColumnKind.Day)],
        [["Коваль", "Олена", "olena.koval@example.org", "+380 50 123 45 67", new DateOnly(2026, 12, 1)]],
        [new ReportFact("Прізвище", "Обов'язкове."), new ReportFact("Телефон", "У міжнародному форматі, наприклад +380501234567.")],
        "Видаліть рядок із прикладом і збережіть файл.",
        IsForImport: true);

    /// <summary>
    /// A row of the wide register.
    /// </summary>
    /// <param name="number">Its number.</param>
    /// <returns>The values.</returns>
    private static IReadOnlyList<object?> WideRow(int number) =>
    [
        $"2026/{number:D6}",
        "Договір про надання послуг з технічного обслуговування",
        "Договір",
        "На розгляді",
        "Лисенко Юлія Олександрівна",
        "Відділ комунікацій",
        ReportDesk.Moment,
        ReportDesk.Moment,
        null,
        ReportDesk.Moment,
        "Мельник Наталія — очікується; Шевчук Тетяна — погоджено",
        "Сума: 12 000,00",
        "кадри, терміново",
        "ТОВ «Промінь»",
        0,
        "Створено в кабінеті",
    ];

    /// <summary>
    /// A row of the register.
    /// </summary>
    /// <param name="number">Its number.</param>
    /// <returns>The values.</returns>
    private static IReadOnlyList<object?> Row(int number) =>
    [
        $"2026/{number:D6}",
        number % 7 == 0 ? "Договір про надання послуг з технічного обслуговування комп'ютерної техніки та програмного забезпечення" : $"Наказ про відрядження № {number}",
        number % 7 == 0 ? "Договір" : "Наказ",
        number % 2 == 0 ? "Іваненко Ґанна Їжаківна" : "Петренко Євген",
        number % 7 == 0 ? 1234.5m * number : null,
        number % 5,
        new DateOnly(2026, 12, 1).AddDays(number % 28),
        ReportDesk.Moment.AddHours(-number),
    ];

    /// <summary>
    /// A signature of the sheet.
    /// </summary>
    /// <param name="number">Its number.</param>
    /// <returns>The record.</returns>
    private static ReportRecord Signature(int number)
    {
        ReportTone[] tones = [ReportTone.Done, ReportTone.Waiting, ReportTone.Refused, ReportTone.Warning, ReportTone.Neutral];
        string[] words = ["Підписано", "Очікує", "Відмовлено", "Анульовано", "Поінформовано"];
        var kind = (number - 1) % tones.Length;
        return new ReportRecord(
            $"{number}. Шевченко Марія Олександрівна",
            [
                new ReportFact("Посада", "Заступниця директора з навчально-виробничої роботи"),
                new ReportFact("Сертифікат", "КНЕДП «Приклад», серійний номер 3FAA9288358EC003040000009A1B2C00"),
                new ReportFact("Час підпису", "24.12.2026, 10:15, за позначкою часу"),
            ],
            tones[kind],
            words[kind]);
    }
}
