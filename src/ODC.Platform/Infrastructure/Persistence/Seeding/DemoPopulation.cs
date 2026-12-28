using System.Globalization;
using System.Text;
using ODC.Platform.Shared.Domain.Access;

namespace ODC.Platform.Infrastructure.Persistence.Seeding;

/// <summary>
/// The demo organizations, units and people (<c>Seed:DemoData</c>): the basic ones every demo start creates — the tests
/// rely on them — and those <see cref="DemoVolume.Full"/> adds. Everybody here is made up: the addresses end in
/// <c>@odc.local</c> and the taxpayer numbers only carry a valid check digit.
/// </summary>
internal static class DemoPopulation
{
    /// <summary>
    /// The domain of every demo address, with its <c>@</c>: no real mailbox has it, so an account there is a demo one.
    /// </summary>
    public const string Domain = "@odc.local";

    /// <summary>
    /// The address of the demo administrator of the full volume, whom <c>tools/DemoData</c> signs in as: the first
    /// administrator (<c>Seed:AdminEmail</c>) has no password until their owner activates the account.
    /// </summary>
    public const string AdministratorEmail = "sysadmin@odc.local";

    /// <summary>
    /// The basic units: code, name, short name, type code, parent code (<see langword="null"/> — the first organization,
    /// empty — an organization of its own).
    /// </summary>
    private static readonly (string Code, string Name, string? Short, string Type, string? Parent)[] BasicUnits =
    [
        ("MGMT", "Дирекція", null, "DIRECTORATE", null),
        ("OFFICE", "Канцелярія", null, "SERVICE", null),
        ("HR", "Відділ кадрів", "ВК", "DIVISION", null),
        ("FIN", "Фінансовий департамент", "ФД", "DEPARTMENT", null),
        ("ACC", "Бухгалтерія", null, "DIVISION", "FIN"),
        ("PLAN", "Відділ фінансового планування", null, "DIVISION", "FIN"),
        ("IT", "Департамент інформаційних технологій", "ДІТ", "DEPARTMENT", null),
        ("DEV", "Відділ розробки", null, "DIVISION", "IT"),
        ("DEV-WEB", "Сектор вебзастосунків", null, "SECTOR", "DEV"),
        ("SUPPORT", "Служба підтримки", null, "SERVICE", "IT"),
        ("LEGAL", "Юридичний відділ", "ЮВ", "DIVISION", null),
        ("COMM", "Відділ комунікацій", null, "DIVISION", null),
        ("LVIV", "Львівська філія", null, "BRANCH", null),
        ("SALES", "Відділ продажу", null, "DIVISION", "LVIV"),
        ("FUND", "Благодійний фонд «Відкриті серця»", "БФ «ВС»", "ORGANIZATION", string.Empty),
        ("FUND-BOARD", "Правління", null, "DIRECTORATE", "FUND"),
        ("FUND-PROJ", "Відділ проєктів", null, "DIVISION", "FUND"),
    ];

    /// <summary>
    /// The units of the full volume, in the same form: more of the first organization and of the fund, and a third
    /// organization.
    /// </summary>
    private static readonly (string Code, string Name, string? Short, string Type, string? Parent)[] FullUnits =
    [
        ("SEC", "Служба безпеки", "СБ", "SERVICE", null),
        ("PROC", "Відділ закупівель", null, "DIVISION", "FIN"),
        ("QA", "Відділ тестування", null, "DIVISION", "IT"),
        ("DATA", "Сектор аналітики даних", null, "SECTOR", "DEV"),
        ("ADMIN", "Адміністративно-господарське управління", "АГУ", "DIRECTORATE", null),
        ("ARCHIVE", "Архів", null, "SERVICE", "ADMIN"),
        ("FLEET", "Транспортна група", null, "TEAM", "ADMIN"),
        ("TRAINING", "Навчальний центр", null, "DIVISION", "HR"),
        ("KYIV", "Київське представництво", null, "BRANCH", null),
        ("KYIV-SALES", "Відділ продажу (Київ)", null, "DIVISION", "KYIV"),
        ("KYIV-SERVICE", "Сервісна служба (Київ)", null, "SERVICE", "KYIV"),
        ("ODESA", "Одеська філія", null, "BRANCH", null),
        ("ODESA-SALES", "Відділ продажу (Одеса)", null, "DIVISION", "ODESA"),
        ("FUND-FIN", "Фінансовий відділ фонду", null, "DIVISION", "FUND"),
        ("FUND-VOL", "Волонтерський центр", null, "TEAM", "FUND"),
        ("NORD", "ТОВ «Північний вітер»", "ТОВ «ПВ»", "ORGANIZATION", string.Empty),
        ("NORD-MGMT", "Дирекція товариства", null, "DIRECTORATE", "NORD"),
        ("NORD-ACC", "Бухгалтерія товариства", null, "DIVISION", "NORD"),
        ("NORD-LEGAL", "Договірний відділ", null, "DIVISION", "NORD"),
        ("NORD-SALES", "Відділ збуту", null, "DIVISION", "NORD"),
        ("NORD-WH", "Склад", null, "SERVICE", "NORD"),
    ];

    /// <summary>
    /// The basic people. The director's number is the one the test certificates of the integration tests carry; whoever
    /// signs a demo document with a real key enters their own number in that account's card.
    /// </summary>
    private static readonly DemoPerson[] BasicStaff =
    [
        new("director@odc.local", "Шевченко", "Олександр", "Іванович", null, SystemRoles.Head, "Генеральний директор", "1234567899"),
        new("deputy@odc.local", "Мельник", "Наталія", "Петрівна", "MGMT", SystemRoles.DeputyHead, "Заступник генерального директора", "3000011113"),
        new("head.it@odc.local", "Бондаренко", "Андрій", "Сергійович", "IT", SystemRoles.HeadOfUnit, "Директор департаменту ІТ", "3000022229"),
        new("head.fin@odc.local", "Ткаченко", "Ірина", "Володимирівна", "FIN", SystemRoles.HeadOfUnit, "Фінансовий директор", "3000033334"),
        new("head.dev@odc.local", "Кравченко", "Дмитро", "Олегович", "DEV", SystemRoles.HeadOfUnit, "Начальник відділу розробки", "3000044440")
        {
            // A second, part-time position shows how one person can work in several units.
            Also = [("DEV-WEB", SystemRoles.Employee, "Архітектор програмного забезпечення")],
        },
        new("engineer@odc.local", "Коваленко", "Марія", "Андріївна", "DEV-WEB", SystemRoles.Employee, "Провідний інженер-програміст", "3000055555"),
        new("clerk@odc.local", "Шевчук", "Тетяна", "Іванівна", "OFFICE", SystemRoles.RecordsClerk, "Діловод", "3000066660"),
        new("hr@odc.local", "Поліщук", "Оксана", "Василівна", "HR", SystemRoles.HrSpecialist, "Інспектор з кадрів", "3000077776"),
        new("press@odc.local", "Лисенко", "Юлія", "Олександрівна", "COMM", SystemRoles.Employee, "Менеджер з комунікацій", "3000088881"),
        new("lviv@odc.local", "Гнатюк", "Роман", "Степанович", "LVIV", SystemRoles.HeadOfUnit, "Директор філії", "3000099997"),
        new("external@odc.local", "Гончаренко", "Максим", "Ігорович", null, SystemRoles.External, "Представник контрагента", "3000111100"),
        new("fund@odc.local", "Олійник", "Світлана", "Миколаївна", "FUND", SystemRoles.Head, "Голова правління", "3000122216"),
        new("hr.fund@odc.local", "Савчук", "Ольга", "Петрівна", "FUND-BOARD", SystemRoles.HrSpecialist, "Менеджер з персоналу", "3000133321"),
        new("projects.fund@odc.local", "Руденко", "Віктор", "Андрійович", "FUND-PROJ", SystemRoles.Employee, "Координатор проєктів", "3000144437"),
    ];

    /// <summary>
    /// The positions of the full volume: unit, role, title and how many people hold it. Their names are made by
    /// <see cref="Generate"/>.
    /// </summary>
    private static readonly Post[] FullPosts =
    [
        new("MGMT", SystemRoles.DeputyHead, "Заступник директора з розвитку"),
        new("MGMT", SystemRoles.Employee, "Помічник керівника", 2),
        new("OFFICE", SystemRoles.HeadOfUnit, "Завідувач канцелярії"),
        new("OFFICE", SystemRoles.RecordsClerk, "Старший діловод"),
        new("OFFICE", SystemRoles.RecordsClerk, "Діловод", 2),
        new("HR", SystemRoles.HeadOfUnit, "Начальник відділу кадрів"),
        new("HR", SystemRoles.HrSpecialist, "Фахівець з кадрів", 2),
        new("TRAINING", SystemRoles.HeadOfUnit, "Керівник навчального центру"),
        new("TRAINING", SystemRoles.Employee, "Тренер", 2),
        new("FIN", SystemRoles.DeputyHeadOfUnit, "Заступник фінансового директора"),
        new("ACC", SystemRoles.HeadOfUnit, "Головний бухгалтер") { Also = [("FUND-FIN", SystemRoles.Employee, "Бухгалтер (за сумісництвом)")] },
        new("ACC", SystemRoles.Employee, "Бухгалтер", 3),
        new("PLAN", SystemRoles.HeadOfUnit, "Начальник відділу фінансового планування"),
        new("PLAN", SystemRoles.Employee, "Економіст", 2),
        new("PROC", SystemRoles.HeadOfUnit, "Начальник відділу закупівель"),
        new("PROC", SystemRoles.Employee, "Фахівець із закупівель", 2),
        new("IT", SystemRoles.DeputyHeadOfUnit, "Заступник директора департаменту ІТ"),
        new("DEV", SystemRoles.DeputyHeadOfUnit, "Заступник начальника відділу розробки"),
        new("DEV", SystemRoles.Employee, "Інженер-програміст", 4) { Also = [("QA", SystemRoles.Employee, "Інженер з автоматизації тестування")] },
        new("DEV-WEB", SystemRoles.HeadOfUnit, "Керівник сектору вебзастосунків"),
        new("DEV-WEB", SystemRoles.Employee, "Інженер-програміст", 3),
        new("DATA", SystemRoles.HeadOfUnit, "Керівник сектору аналітики"),
        new("DATA", SystemRoles.Employee, "Аналітик даних", 2),
        new("QA", SystemRoles.HeadOfUnit, "Начальник відділу тестування"),
        new("QA", SystemRoles.Employee, "Інженер з тестування", 3),
        new("SUPPORT", SystemRoles.HeadOfUnit, "Керівник служби підтримки"),
        new("SUPPORT", SystemRoles.Employee, "Фахівець підтримки", 3),
        new("SUPPORT", SystemRoles.Employee, "Фахівець підтримки (звільнений)") { IsBlocked = true },
        new("LEGAL", SystemRoles.HeadOfUnit, "Начальник юридичного відділу"),
        new("LEGAL", SystemRoles.Employee, "Юрисконсульт", 2) { Also = [("NORD-LEGAL", SystemRoles.Employee, "Юрисконсульт (за договором)")] },
        new("COMM", SystemRoles.HeadOfUnit, "Начальник відділу комунікацій"),
        new("COMM", SystemRoles.Employee, "Редактор"),
        new("SEC", SystemRoles.HeadOfUnit, "Керівник служби безпеки"),
        new("SEC", SystemRoles.Employee, "Інспектор з безпеки", 2),
        new("ADMIN", SystemRoles.HeadOfUnit, "Начальник адміністративно-господарського управління"),
        new("ARCHIVE", SystemRoles.RecordsClerk, "Архіваріус"),
        new("ARCHIVE", SystemRoles.Employee, "Зберігач фондів"),
        new("FLEET", SystemRoles.Employee, "Водій", 2),
        new("LVIV", SystemRoles.DeputyHeadOfUnit, "Заступник директора філії"),
        new("LVIV", SystemRoles.RecordsClerk, "Діловод філії"),
        new("SALES", SystemRoles.HeadOfUnit, "Начальник відділу продажу"),
        new("SALES", SystemRoles.Employee, "Менеджер з продажу", 3),
        new("SALES", SystemRoles.Employee, "Менеджер з продажу (новий)") { AwaitsActivation = true },
        new("KYIV", SystemRoles.HeadOfUnit, "Керівник представництва"),
        new("KYIV", SystemRoles.RecordsClerk, "Діловод представництва"),
        new("KYIV-SALES", SystemRoles.HeadOfUnit, "Начальник відділу продажу"),
        new("KYIV-SALES", SystemRoles.Employee, "Менеджер з продажу", 3),
        new("KYIV-SALES", SystemRoles.Employee, "Стажер") { AwaitsActivation = true },
        new("KYIV-SERVICE", SystemRoles.HeadOfUnit, "Керівник сервісної служби"),
        new("KYIV-SERVICE", SystemRoles.Employee, "Сервісний інженер", 2),
        new("ODESA", SystemRoles.HeadOfUnit, "Директор філії"),
        new("ODESA", SystemRoles.HrSpecialist, "Інспектор з кадрів філії"),
        new("ODESA-SALES", SystemRoles.HeadOfUnit, "Начальник відділу продажу"),
        new("ODESA-SALES", SystemRoles.Employee, "Менеджер з продажу", 2),
        new(null, SystemRoles.External, "Представник підрядника", 3),
        new("FUND", SystemRoles.DeputyHead, "Заступник голови правління"),
        new("FUND-BOARD", SystemRoles.RecordsClerk, "Секретар правління"),
        new("FUND-BOARD", SystemRoles.Employee, "Член правління", 2),
        new("FUND-PROJ", SystemRoles.HeadOfUnit, "Керівник відділу проєктів"),
        new("FUND-PROJ", SystemRoles.Employee, "Менеджер проєктів", 3),
        new("FUND-FIN", SystemRoles.HeadOfUnit, "Головний бухгалтер фонду"),
        new("FUND-FIN", SystemRoles.Employee, "Фахівець з фандрейзингу"),
        new("FUND-VOL", SystemRoles.HeadOfUnit, "Координатор волонтерів"),
        new("FUND-VOL", SystemRoles.Employee, "Волонтер", 4) { Also = [("COMM", SystemRoles.Employee, "Автор публікацій (за сумісництвом)")] },
        new("FUND-VOL", SystemRoles.Employee, "Волонтер (запрошений)") { AwaitsActivation = true },
        new("FUND", SystemRoles.External, "Представник донора", 2),
        new("NORD", SystemRoles.Head, "Директор товариства"),
        new("NORD-MGMT", SystemRoles.DeputyHead, "Комерційний директор"),
        new("NORD-MGMT", SystemRoles.RecordsClerk, "Офіс-менеджер"),
        new("NORD-MGMT", SystemRoles.HrSpecialist, "Менеджер з персоналу"),
        new("NORD-ACC", SystemRoles.HeadOfUnit, "Головний бухгалтер товариства"),
        new("NORD-ACC", SystemRoles.Employee, "Бухгалтер", 2),
        new("NORD-LEGAL", SystemRoles.HeadOfUnit, "Начальник договірного відділу"),
        new("NORD-LEGAL", SystemRoles.Employee, "Фахівець з договірної роботи"),
        new("NORD-SALES", SystemRoles.HeadOfUnit, "Начальник відділу збуту"),
        new("NORD-SALES", SystemRoles.Employee, "Менеджер зі збуту", 4),
        new("NORD-WH", SystemRoles.HeadOfUnit, "Завідувач складу"),
        new("NORD-WH", SystemRoles.Employee, "Комірник", 2),
        new("NORD", SystemRoles.External, "Представник перевізника"),
    ];

    /// <summary>
    /// Last names that read the same for a man and a woman.
    /// </summary>
    private static readonly string[] LastNames =
    [
        "Петренко", "Іваненко", "Савченко", "Кузьменко", "Марченко", "Тимошенко", "Романенко", "Павленко", "Левченко", "Харченко",
        "Мельничук", "Ковальчук", "Романюк", "Костюк", "Ткачук", "Семенюк", "Гуменюк", "Данилюк", "Мазур", "Бойко",
        "Кушнір", "Коваль", "Литвин", "Яковенко", "Юрченко", "Кириленко", "Назаренко", "Діденко", "Демченко", "Захарченко",
        "Остапенко", "Федоренко", "Пономаренко", "Василенко", "Зінченко", "Нестеренко", "Клименко", "Гриценко", "Тарасенко", "Власенко",
        "Радченко", "Симоненко", "Приходько", "Сидоренко", "Карпенко", "Міщенко", "Гордієнко", "Стельмах", "Вакуленко", "Дорошенко",
    ];

    /// <summary>
    /// Men's first names.
    /// </summary>
    private static readonly string[] MaleNames =
    [
        "Андрій", "Богдан", "Василь", "Віталій", "Володимир", "Денис", "Євген", "Ігор", "Микола", "Назар",
        "Олег", "Павло", "Сергій", "Тарас", "Юрій", "Ярослав", "Артем", "Максим", "Остап", "Степан",
    ];

    /// <summary>
    /// Women's first names.
    /// </summary>
    private static readonly string[] FemaleNames =
    [
        "Анна", "Вікторія", "Галина", "Дарина", "Катерина", "Людмила", "Надія", "Олена", "Соломія", "Софія",
        "Тетяна", "Христина", "Яна", "Ірина", "Леся", "Марта", "Зоряна", "Валентина", "Алла", "Юлія",
    ];

    /// <summary>
    /// Patronymics: a man's and a woman's of the same father.
    /// </summary>
    private static readonly (string Male, string Female)[] Patronymics =
    [
        ("Андрійович", "Андріївна"), ("Богданович", "Богданівна"), ("Васильович", "Василівна"), ("Віталійович", "Віталіївна"),
        ("Володимирович", "Володимирівна"), ("Миколайович", "Миколаївна"), ("Олегович", "Олегівна"), ("Павлович", "Павлівна"),
        ("Сергійович", "Сергіївна"), ("Юрійович", "Юріївна"), ("Ігорович", "Ігорівна"), ("Тарасович", "Тарасівна"),
    ];

    /// <summary>
    /// How the letters of a name are written in an address (the official transliteration, simplified).
    /// </summary>
    private static readonly Dictionary<char, string> Latin = new()
    {
        ['а'] = "a", ['б'] = "b", ['в'] = "v", ['г'] = "h", ['ґ'] = "g", ['д'] = "d", ['е'] = "e", ['є'] = "ie", ['ж'] = "zh",
        ['з'] = "z", ['и'] = "y", ['і'] = "i", ['ї'] = "i", ['й'] = "i", ['к'] = "k", ['л'] = "l", ['м'] = "m", ['н'] = "n",
        ['о'] = "o", ['п'] = "p", ['р'] = "r", ['с'] = "s", ['т'] = "t", ['у'] = "u", ['ф'] = "f", ['х'] = "kh", ['ц'] = "ts",
        ['ч'] = "ch", ['ш'] = "sh", ['щ'] = "shch", ['ю'] = "iu", ['я'] = "ia",
    };

    /// <summary>
    /// The people of the full volume, made once.
    /// </summary>
    private static readonly Lazy<DemoPerson[]> FullStaff = new(Generate);

    /// <summary>
    /// Gets the units of a volume.
    /// </summary>
    /// <param name="volume">The volume.</param>
    /// <returns>Code, name, short name, type code and parent code of each unit, parents first.</returns>
    public static IReadOnlyList<(string Code, string Name, string? Short, string Type, string? Parent)> UnitsOf(DemoVolume volume)
        => volume == DemoVolume.Full ? [.. BasicUnits, .. FullUnits] : BasicUnits;

    /// <summary>
    /// Gets the people of a volume.
    /// </summary>
    /// <param name="volume">The volume.</param>
    /// <returns>The people, the basic ones first.</returns>
    public static IReadOnlyList<DemoPerson> StaffOf(DemoVolume volume)
        => volume == DemoVolume.Full ? [.. BasicStaff, .. FullStaff.Value] : BasicStaff;

    /// <summary>
    /// Makes the people of the full volume: the same ones on every start, since an account is found by its address.
    /// </summary>
    /// <returns>The people.</returns>
    private static DemoPerson[] Generate()
    {
        var people = new List<DemoPerson>
        {
            new(AdministratorEmail, "Адміністратор", "Демонстраційний", "Системний", null, SystemRoles.Administrator, "Системний адміністратор", NumberOf(0)),
        };
        var taken = new HashSet<string>(BasicStaff.Select(static p => p.Email), StringComparer.OrdinalIgnoreCase) { AdministratorEmail };
        var index = 0;
        foreach (var post in FullPosts)
        {
            for (var i = 0; i < post.Count; i++)
            {
                index++;
                var woman = index % 2 == 0;
                var first = (woman ? FemaleNames : MaleNames)[(index * 7) % MaleNames.Length];
                var father = Patronymics[(index * 5) % Patronymics.Length];
                var last = LastNames[((index * 11) + (index / LastNames.Length)) % LastNames.Length];
                var address = AddressOf(first, last, taken);

                // The other positions belong to the first holder of a post, so nobody gets them twice.
                people.Add(new DemoPerson(address, last, first, woman ? father.Female : father.Male, post.Unit, post.Role, post.Title, NumberOf(index))
                {
                    Also = i == 0 ? post.Also : [],
                    AwaitsActivation = post.AwaitsActivation,
                    IsBlocked = post.IsBlocked,
                });
            }
        }

        return [.. people];
    }

    /// <summary>
    /// Makes an address nobody has yet: the first letter of the name and the last name, then a number.
    /// </summary>
    /// <param name="first">The first name.</param>
    /// <param name="last">The last name.</param>
    /// <param name="taken">The addresses in use; the new one is added.</param>
    /// <returns>The address.</returns>
    private static string AddressOf(string first, string last, HashSet<string> taken)
    {
        var name = $"{Transliterate(first)[0]}.{Transliterate(last)}";
        for (var number = 1; ; number++)
        {
            var address = number == 1 ? $"{name}@odc.local" : $"{name}{number.ToString(CultureInfo.InvariantCulture)}@odc.local";
            if (taken.Add(address))
            {
                return address;
            }
        }
    }

    /// <summary>
    /// Writes a name in Latin letters.
    /// </summary>
    /// <param name="text">The name.</param>
    /// <returns>The name in lower-case Latin letters.</returns>
    private static string Transliterate(string text)
    {
        var builder = new StringBuilder(text.Length + 4);
        foreach (var letter in text.ToLowerInvariant())
        {
            // The soft sign and the apostrophe are not written.
            if (Latin.TryGetValue(letter, out var latin))
            {
                builder.Append(latin);
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Makes a taxpayer number with a valid check digit (the weights of <c>TaxNumber</c>).
    /// </summary>
    /// <param name="index">The person's number.</param>
    /// <returns>Ten digits.</returns>
    private static string NumberOf(int index)
    {
        ReadOnlySpan<int> weights = [-1, 5, 7, 9, 4, 6, 10, 5, 7];
        var digits = (310000000 + index).ToString(CultureInfo.InvariantCulture);
        var sum = 0;
        for (var i = 0; i < weights.Length; i++)
        {
            sum += weights[i] * (digits[i] - '0');
        }

        return digits + ((((sum % 11) + 11) % 11) % 10).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// A position of the full volume.
    /// </summary>
    /// <param name="Unit">The unit's code (<see langword="null"/> — the first organization).</param>
    /// <param name="Role">The role's code.</param>
    /// <param name="Title">The title.</param>
    /// <param name="Count">How many people hold it.</param>
    private sealed record Post(string? Unit, string Role, string Title, int Count = 1)
    {
        /// <summary>
        /// Gets the other positions of the first holder.
        /// </summary>
        public IReadOnlyList<(string Unit, string Role, string Title)> Also { get; init; } = [];

        /// <summary>
        /// Gets a value indicating whether the holders await activation.
        /// </summary>
        public bool AwaitsActivation { get; init; }

        /// <summary>
        /// Gets a value indicating whether the holders are blocked.
        /// </summary>
        public bool IsBlocked { get; init; }
    }
}
