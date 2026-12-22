/**
 * First names in the vocative by how they form it. The cabinet greets by name only where it is sure of the form: an address in
 * the nominative («Добрий день, Олександр») is a mistake, and so would be a guessed ending of a rare or foreign name.
 */
const names = {
    /** A hard consonant takes «е»: Олександр — Олександре. */
    e: `Адам Альберт Антон Артем Артур Богдан Борис В'ячеслав Вадим Валентин Віктор Владислав Володимир Всеволод Герман Гліб
        Давид Денис Едуард Євген Захар Іван Йосип Кирил Клим Костянтин Леонід Лук'ян Мар'ян Максим Марат Мартин
        Мирон Мирослав Назар Нестор Олександр Остап Павлин Пилип Радислав Ренат Роберт Родіон Роман Ростислав Руслан Святослав
        Северин Семен Станіслав Степан Тарас Тимур Тихон Устим Филип Любомир Яромир Ярослав Ян Юліан`,
    /** «й» becomes «ю»: Андрій — Андрію. */
    yu: `Авксентій Анатолій Андрій Арсеній Аркадій Валерій Василій Віталій Геннадій Георгій Григорій Дмитрій Євгеній Євстахій Зіновій
        Матвій Мусій Олексій Прокопій Сергій Тимофій Юрій Юлій`,
    /** «о» of men's names becomes «е»: Дмитро — Дмитре. */
    o: `Гаврило Данило Дмитро Кирило Михайло Павло Петро Самійло`,
    /** «а» becomes «о»: Олена — Олено, Микола — Миколо. */
    a: `Алевтина Алла Альбіна Аліна Аліса Ангеліна Анна Антоніна Богдана Валентина Варвара Василина Вероніка Вікторина Віра Віталіна
        Влада Владислава Галина Ганна Дарина Діана Діна Емма Єва Єлизавета Жанна Зіна Зоряна Іванна Інга Інна Ірина Калина Карина
        Катерина Кіра Крістіна Лариса Леоніла Ліна Людмила Любава Маргарита Марина Мар'яна Марта Марфа Меланка Мирослава Микита
        Микола Ніна Оксана Олександра Олена Ольга Поліна Регіна Роксолана Роксана Руслана Світлана Сніжана Станіслава Тамара
        Тетяна Уляна Христина Яна Ярина Ярослава Сава Хома Лука Кузьма`,
    /** «ія» becomes «іє»: Марія — Маріє. */
    iya: `Анастасія Вікторія Євгенія Емілія Євдокія Лідія Лілія Марія Наталія Надія Олімпія Софія Соломія Стефанія Юлія`,
    /** Forms of their own. */
    own: {
        Василь: "Василю",
        Ігор: "Ігорю",
        Олег: "Олеже",
        Лев: "Леве",
        Любов: "Любове",
        Яків: "Якове",
        Федір: "Федоре",
        Антін: "Антоне",
        Ілля: "Ілле",
        Марко: "Марку",
        Наталя: "Наталю",
        Леся: "Лесю",
        Олеся: "Олесю",
        Катря: "Катре",
        Зоя: "Зоє",
        Майя: "Майє",
        "Дар'я": "Дар'є",
    },
} as const;

/**
 * Reads a list of names written over several lines.
 * @param list The list.
 * @returns The names.
 */
const read = (list: string) => list.split(/\s+/).filter(Boolean);

/** Every known name with its vocative. */
const vocatives = new Map<string, string>([
    ...read(names.e).map((name) => [name, `${name}е`] as const),
    ...read(names.yu).map((name) => [name, `${name.slice(0, -1)}ю`] as const),
    ...read(names.o).map((name) => [name, `${name.slice(0, -1)}е`] as const),
    ...read(names.a).map((name) => [name, `${name.slice(0, -1)}о`] as const),
    ...read(names.iya).map((name) => [name, `${name.slice(0, -1)}є`] as const),
    ...Object.entries(names.own),
]);

/**
 * The form of a first name to address its person with, in the language of the interface.
 * @param firstName The first name as the profile keeps it.
 * @param locale The language of the interface.
 * @returns The name to greet with, or null when its Ukrainian vocative is not known (greet without a name then).
 */
export function addressName(firstName: string, locale: string): string | null {
    const name = firstName.trim().replace(/[’ʼ]/g, "'");
    if (!name) {
        return null;
    }

    return locale.startsWith("uk") ? (vocatives.get(name) ?? null) : name;
}
