using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Shared.Domain.Access;

namespace ODC.Modules.Documents.Packs.Domain;

/// <summary>
/// The pack of the personnel department: orders with numbers of their own, statements of employees and related papers.
/// </summary>
internal static class HrPack
{
    /// <summary>
    /// The last option of an open list.
    /// </summary>
    private const string Other = "Інше";

    /// <summary>
    /// Defines the pack.
    /// </summary>
    /// <returns>The pack.</returns>
    public static DocumentPack Define() => new(
        "hr",
        1,
        "Кадрові документи",
        "Накази про прийняття, звільнення, відпустки й відрядження, заяви працівників, посадові інструкції та графіки.",
        300,
        [.. Orders(), .. Statements(), .. Papers()],
        new DocumentPackRoute(
            "Кадровий наказ",
            [
                new DocumentPackStep(SystemRoles.HrSpecialist, "Фахівець з персоналу", ParticipantRole.Approve),
                new DocumentPackStep(SystemRoles.Head, "Керівник організації", ParticipantRole.Sign),
            ]));

    /// <summary>
    /// The orders; each kind counts on its own.
    /// </summary>
    /// <returns>The types.</returns>
    private static DocumentPackType[] Orders() =>
    [
        new(
            "hr-hire",
            "Наказ про прийняття на роботу",
            "Прийняття працівника: посада, дата початку та умови.",
            "к-пр",
            TakesRoute: true,
            [
                Employee(),
                PackFields.Text("position", "Посада", isRequired: true),
                PackFields.Text("department", "Підрозділ"),
                PackFields.Date("start_date", "Дата початку роботи", isRequired: true),
                PackFields.Choice("contract_type", "Умови прийняття", "Безстроково", "На визначений строк", "На час виконання певної роботи", "За сумісництвом", Other),
                PackFields.Number("salary", "Оклад, грн"),
                PackFields.Flag("probation", "Із випробуванням"),
                PackFields.Number("probation_days", "Тривалість випробування, днів"),
            ]),
        new(
            "hr-dismissal",
            "Наказ про звільнення",
            "Звільнення працівника: дата й підстава.",
            "к-зв",
            TakesRoute: true,
            [
                Employee(),
                PackFields.Text("position", "Посада"),
                PackFields.Date("last_day", "Дата звільнення", isRequired: true),
                PackFields.Choice("reason", "Підстава звільнення", "За згодою сторін", "За власним бажанням", "Закінчення строку договору", "Переведення до іншого роботодавця", "Скорочення", Other),
                PackFields.Text("reason_details", "Уточнення підстави"),
            ]),
        new(
            "hr-transfer",
            "Наказ про переведення",
            "Переведення на іншу посаду або до іншого підрозділу.",
            "к-пв",
            TakesRoute: true,
            [
                Employee(),
                PackFields.Text("from_position", "Попередня посада"),
                PackFields.Text("to_position", "Нова посада", isRequired: true),
                PackFields.Text("to_department", "Новий підрозділ"),
                PackFields.Date("start_date", "Дата переведення", isRequired: true),
                PackFields.Choice("term", "Строк переведення", "Постійно", "Тимчасово"),
            ]),
        new(
            "hr-leave",
            "Наказ про відпустку",
            "Надання відпустки працівникові.",
            "к-вп",
            TakesRoute: true,
            [Employee(), LeaveKind(), .. Period(), PackFields.Number("days", "Кількість днів")]),
        new(
            "hr-trip",
            "Наказ про відрядження",
            "Відрядження працівника: куди, коли й навіщо.",
            "к-вд",
            TakesRoute: true,
            [
                Employee(),
                PackFields.Text("destination", "Місце відрядження", isRequired: true),
                .. Period(),
                PackFields.Multiline("purpose", "Мета відрядження"),
            ]),
        new(
            "hr-incentive",
            "Наказ про заохочення або стягнення",
            "Заохочення чи стягнення та його підстава.",
            "к-зс",
            TakesRoute: true,
            [
                Employee(),
                PackFields.Choice("measure", "Вид рішення", "Подяка", "Премія", "Інше заохочення", "Догана", "Інше стягнення"),
                PackFields.Number("amount", "Сума, грн"),
                PackFields.Multiline("grounds", "Підстава рішення"),
            ]),
    ];

    /// <summary>
    /// The statements of employees, numbered by the shared sequence.
    /// </summary>
    /// <returns>The types.</returns>
    private static DocumentPackType[] Statements() =>
    [
        new(
            "hr-hire-request",
            "Заява про прийняття на роботу",
            "Заява людини, яка влаштовується на роботу.",
            null,
            TakesRoute: false,
            [Employee(), PackFields.Text("position", "Посада", isRequired: true), PackFields.Date("start_date", "Бажана дата початку")]),
        new(
            "hr-dismissal-request",
            "Заява про звільнення",
            "Заява працівника про звільнення.",
            null,
            TakesRoute: false,
            [Employee(), PackFields.Date("last_day", "Бажана дата звільнення", isRequired: true), PackFields.Text("reason", "Причина")]),
        new(
            "hr-leave-request",
            "Заява про відпустку",
            "Заява працівника про відпустку.",
            null,
            TakesRoute: false,
            [Employee(), LeaveKind(), .. Period()]),
        new(
            "hr-aid-request",
            "Заява на матеріальну допомогу",
            "Прохання працівника про матеріальну допомогу.",
            null,
            TakesRoute: false,
            [Employee(), PackFields.Text("reason", "Причина", isRequired: true), PackFields.Number("amount", "Сума, грн")]),
    ];

    /// <summary>
    /// The other papers of the department.
    /// </summary>
    /// <returns>The types.</returns>
    private static DocumentPackType[] Papers() =>
    [
        new(
            "hr-job-description",
            "Посадова інструкція",
            "Обов'язки, права й відповідальність за посадою.",
            null,
            TakesRoute: false,
            [PackFields.Text("position", "Посада", isRequired: true), PackFields.Text("department", "Підрозділ"), PackFields.Date("valid_from", "Діє з")]),
        new(
            "hr-leave-schedule",
            "Графік відпусток",
            "Черговість відпусток працівників на рік.",
            null,
            TakesRoute: false,
            [PackFields.Number("year", "Рік"), PackFields.Text("department", "Підрозділ")]),
        new(
            "hr-overtime",
            "Службова записка про надурочну роботу",
            "Обґрунтування надурочної роботи та її тривалість.",
            null,
            TakesRoute: false,
            [
                Employee(),
                PackFields.Date("work_date", "Дата роботи", isRequired: true),
                PackFields.Number("hours", "Кількість годин"),
                PackFields.Multiline("purpose", "Причина надурочної роботи"),
            ]),
    ];

    /// <summary>
    /// Whom the document is about.
    /// </summary>
    /// <returns>The field.</returns>
    private static DocumentFieldDefinition Employee() => PackFields.Text("employee", "ПІБ працівника", isRequired: true);

    /// <summary>
    /// The kind of a leave.
    /// </summary>
    /// <returns>The field.</returns>
    private static DocumentFieldDefinition LeaveKind()
        => PackFields.Choice("leave_kind", "Вид відпустки", "Щорічна", "Додаткова", "Навчальна", "У зв'язку з вагітністю та пологами", "Для догляду за дитиною", "Без збереження заробітної плати", Other);

    /// <summary>
    /// The first and the last day.
    /// </summary>
    /// <returns>The fields.</returns>
    private static DocumentFieldDefinition[] Period() => [PackFields.Date("from", "Перший день", isRequired: true), PackFields.Date("to", "Останній день", isRequired: true)];
}
