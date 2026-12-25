using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Shared.Domain.Access;

namespace ODC.Modules.Documents.Packs.Domain;

/// <summary>
/// The pack of a school, a college or a university: orders, minutes of councils, the papers of teaching and of students.
/// </summary>
internal static class EducationPack
{
    /// <summary>
    /// The month a school year begins.
    /// </summary>
    private const int FirstMonth = 9;

    /// <summary>
    /// Defines the pack.
    /// </summary>
    /// <param name="today">The Kyiv day the school years are counted from.</param>
    /// <returns>The pack.</returns>
    public static DocumentPack Define(DateOnly today) => new(
        "education",
        1,
        "Освіта",
        "Накази закладу освіти, протоколи рад, навчальні плани й програми, відомості, довідки та заяви здобувачів.",
        500,
        [.. Orders(today), .. Minutes(today), .. Teaching(today), .. Students(today)],
        new DocumentPackRoute(
            "Наказ закладу освіти",
            [
                new DocumentPackStep(SystemRoles.DeputyHead, "Заступник керівника", ParticipantRole.Approve),
                new DocumentPackStep(SystemRoles.Head, "Керівник організації", ParticipantRole.Sign),
            ]));

    /// <summary>
    /// The orders; each kind counts on its own.
    /// </summary>
    /// <param name="today">The Kyiv day.</param>
    /// <returns>The types.</returns>
    private static DocumentPackType[] Orders(DateOnly today) =>
    [
        new(
            "education-order",
            "Наказ з основної діяльності",
            "Організація освітнього процесу та роботи закладу.",
            "од",
            TakesRoute: true,
            [SchoolYear(today), PackFields.Date("effective_date", "Набирає чинності")]),
        new(
            "education-enrolment",
            "Наказ про зарахування",
            "Зарахування здобувачів освіти.",
            "зр",
            TakesRoute: true,
            [
                .. StudentPlace(today),
                PackFields.Date("effective_date", "Дата зарахування", isRequired: true),
                PackFields.Text("grounds", "Підстава"),
            ]),
        new(
            "education-expulsion",
            "Наказ про відрахування",
            "Відрахування здобувача освіти та його причина.",
            "вр",
            TakesRoute: true,
            [
                .. StudentPlace(today),
                PackFields.Date("effective_date", "Дата відрахування", isRequired: true),
                PackFields.Choice("reason", "Причина відрахування", "Завершення навчання", "За власним бажанням", "Переведення до іншого закладу", "Невиконання навчального плану", "Інше"),
            ]),
        new(
            "education-transfer",
            "Наказ про переведення здобувачів",
            "Переведення до іншого класу, групи, курсу або форми навчання.",
            "пз",
            TakesRoute: true,
            [
                SchoolYear(today),
                PackFields.Text("from_group", "З класу або групи"),
                PackFields.Text("to_group", "До класу або групи"),
                PackFields.Date("effective_date", "Дата переведення", isRequired: true),
            ]),
    ];

    /// <summary>
    /// The minutes of the councils; each council counts on its own.
    /// </summary>
    /// <param name="today">The Kyiv day.</param>
    /// <returns>The types.</returns>
    private static DocumentPackType[] Minutes(DateOnly today) =>
    [
        new("education-teachers-council", "Протокол педагогічної ради", "Перебіг і рішення засідання педагогічної ради.", "пр", TakesRoute: false, Meeting(today)),
        new("education-academic-council", "Протокол вченої ради", "Перебіг і рішення засідання вченої ради.", "вч", TakesRoute: false, Meeting(today)),
    ];

    /// <summary>
    /// The papers of teaching.
    /// </summary>
    /// <param name="today">The Kyiv day.</param>
    /// <returns>The types.</returns>
    private static DocumentPackType[] Teaching(DateOnly today) =>
    [
        new(
            "education-curriculum",
            "Навчальний план",
            "Перелік предметів або дисциплін і розподіл годин.",
            null,
            TakesRoute: false,
            [SchoolYear(today), Specialty(), StudyForm()]),
        new(
            "education-syllabus",
            "Робоча програма",
            "Зміст предмета або дисципліни, години та оцінювання.",
            null,
            TakesRoute: false,
            [
                PackFields.Text("subject", "Предмет або дисципліна", isRequired: true),
                SchoolYear(today),
                Specialty(),
                PackFields.Number("hours", "Кількість годин"),
                PackFields.Text("teacher", "ПІБ викладача"),
            ]),
        new(
            "education-timetable",
            "Розклад занять",
            "Розклад занять класу, групи або закладу.",
            null,
            TakesRoute: false,
            [SchoolYear(today), Term(), Group()]),
        new(
            "education-grade-sheet",
            "Відомість успішності",
            "Результати навчання класу або групи.",
            "ву",
            TakesRoute: false,
            [
                SchoolYear(today),
                Term(),
                Group(),
                PackFields.Text("subject", "Предмет або дисципліна", isRequired: true),
                PackFields.Text("teacher", "ПІБ викладача"),
            ]),
    ];

    /// <summary>
    /// The papers of students.
    /// </summary>
    /// <param name="today">The Kyiv day.</param>
    /// <returns>The types.</returns>
    private static DocumentPackType[] Students(DateOnly today) =>
    [
        new(
            "education-study-certificate",
            "Довідка про навчання",
            "Підтвердження, що людина навчається в закладі.",
            "дн",
            TakesRoute: false,
            [.. StudentPlace(today), PackFields.Text("issued_for", "Куди подається")]),
        new(
            "education-transcript",
            "Академічна довідка",
            "Вивчені предмети або дисципліни та результати.",
            "ад",
            TakesRoute: false,
            [Student(), Specialty(), StudyForm(), PackFields.Date("from", "Початок навчання"), PackFields.Date("to", "Кінець навчання")]),
        new(
            "education-student-request",
            "Заява здобувача",
            "Звернення здобувача освіти до закладу.",
            null,
            TakesRoute: false,
            [Student(), Group(), PackFields.Multiline("request", "Суть заяви")]),
        new(
            "education-practice-report",
            "Звіт про практику",
            "Звіт здобувача про проходження практики.",
            null,
            TakesRoute: false,
            [
                .. StudentPlace(today),
                PackFields.Text("place", "Місце практики", isRequired: true),
                PackFields.Date("from", "Початок практики"),
                PackFields.Date("to", "Кінець практики"),
                PackFields.Text("supervisor", "Керівник практики"),
            ]),
    ];

    /// <summary>
    /// A student and where they study.
    /// </summary>
    /// <param name="today">The Kyiv day.</param>
    /// <returns>The fields.</returns>
    private static DocumentFieldDefinition[] StudentPlace(DateOnly today) => [Student(), Group(), SchoolYear(today), StudyForm(), Specialty()];

    /// <summary>
    /// What the minutes of a council tell.
    /// </summary>
    /// <param name="today">The Kyiv day.</param>
    /// <returns>The fields.</returns>
    private static DocumentFieldDefinition[] Meeting(DateOnly today) =>
    [
        SchoolYear(today),
        PackFields.Date("meeting_date", "Дата засідання", isRequired: true),
        PackFields.Text("chair", "Голова"),
        PackFields.Text("secretary", "Секретар"),
        PackFields.Number("attended", "Кількість присутніх"),
        PackFields.Multiline("agenda", "Порядок денний"),
    ];

    /// <summary>
    /// The name of a student.
    /// </summary>
    /// <returns>The field.</returns>
    private static DocumentFieldDefinition Student() => PackFields.Text("student", "ПІБ здобувача", isRequired: true);

    /// <summary>
    /// The class or the group.
    /// </summary>
    /// <returns>The field.</returns>
    private static DocumentFieldDefinition Group() => PackFields.Text("group", "Клас або група");

    /// <summary>
    /// The specialty.
    /// </summary>
    /// <returns>The field.</returns>
    private static DocumentFieldDefinition Specialty() => PackFields.Text("specialty", "Спеціальність");

    /// <summary>
    /// The half of a school year.
    /// </summary>
    /// <returns>The field.</returns>
    private static DocumentFieldDefinition Term() => PackFields.Choice("term", "Семестр", "I", "II");

    /// <summary>
    /// The form of studies.
    /// </summary>
    /// <returns>The field.</returns>
    private static DocumentFieldDefinition StudyForm() => PackFields.Choice("study_form", "Форма навчання", "Очна (денна)", "Вечірня", "Заочна", "Дистанційна", "Дуальна", "Інша");

    /// <summary>
    /// The school year: the current one, the one before and the next one. The keeper of the types adds later ones by hand.
    /// </summary>
    /// <param name="today">The Kyiv day.</param>
    /// <returns>The field.</returns>
    private static DocumentFieldDefinition SchoolYear(DateOnly today)
    {
        var first = today.Month >= FirstMonth ? today.Year : today.Year - 1;
        return PackFields.Choice("school_year", "Навчальний рік", $"{first - 1}/{first}", $"{first}/{first + 1}", $"{first + 1}/{first + 2}");
    }
}
