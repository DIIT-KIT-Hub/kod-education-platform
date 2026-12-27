/**
 * The words of the manual's search: the common part of a word's forms (a light stemmer of Ukrainian and English), the words
 * that carry no meaning in a question, and what people type for the things the manual calls otherwise.
 */

/**
 * Words that say nothing about what is looked for (without apostrophes, as {@link Token.key}).
 */
const stopWords = new Set(
    (
        "а або але б без би був була було бути в вас ваш ваша ваше ваші ви від він вона вони все де для до з за зі і із й його її їх " +
        "ж же и коли куди ли мене мені мій мої моє моя може можна можу на над нам нас наш не ні ну о об от по потрібно при про " +
        "свій свої свою себе та так там те ти то тобі той треба тут у хочу це цей ці ця чи чим чого чому ще що щоб щодо я яка " +
        "яке який які якщо як " +
        "a about an and any are as at be by can could did do does doesnt dont for from have how i if in into is isnt it its me my " +
        "not of on or our should so that the their there these this to was we what when where which who why will with you your"
    ).split(" "),
);

/**
 * Tells whether a word carries no meaning of its own in a query.
 * @param key The word as {@link Token.key}.
 * @returns Whether the search ignores it.
 */
export function isStopWord(key: string): boolean {
    return stopWords.has(key);
}

/**
 * The shortest word that is stemmed: shorter ones have too little left without their ending.
 */
const shortestStemmed = 4;

/**
 * Words whose last letters only look like a verb's ending («маршрути» is no infinitive like «скинути», «проблем» no
 * instrumental like «паролем»): every form of them begins with its stem.
 */
const wholeStems =
    /^(?:адресат|архів|атрибут|аудит|витрат|втрат|депутат|журнал|запит|інститут|кандидат|канал|кімнат|ліміт|маршрут|матеріал|новин|оплат|оригінал|памят|персонал|портал|правил|проблем|програм|режим|реквізит|результат|сертифікат|систем|статут|термінал|токен|формат|цитат|чат)/u;

/**
 * Verbs, the nouns made of them and participles, each with the fewest letters its stem keeps: «підписати», «підписує»,
 * «підписання», «підписано» → «підпис».
 */
const verbalEndings: readonly RegExp[] = [
    // Infinitives, the past, the present, the imperative and the gerund.
    /^(\p{L}{3,}?)(?:[ую]ва|[аяиіую])ти$/u,
    /^(\p{L}{3,}?)(?:[ую]ва|[иую])(?:в|вши|л[аои])$/u,
    /^(\p{L}{5,}?)[ая](?:в|вши|л[аои])$/u,
    /^(\p{L}{3,}?)[аяую]?(?:єте|ємо|єш|єть|є|ють)$/u,
    /^(\p{L}{3,}?)(?:[ую]ю|ить|ять|ать|уть|ите|ете|имо|емо|иш|еш)$/u,
    /^(\p{L}{3,}?)(?:[аяиіую]йте|іть)$/u,
    /^(\p{L}{3,}[жчшщ])те$/u,
    /^(\p{L}{3,}?)[аяую]{1,2}чи$/u,
    // Nouns of an action: «видалення», «у підписанні», «звернень», «закриття».
    /^(\p{L}{3,}?)(?:[оую]ва|[аяеиу])(?:нн|тт)(?:я|ю|і|ям|ями|ях)$/u,
    /^(\p{L}{3,}?)(?:[ую]ва|[ая])нь$/u,
    /^(\p{L}{4,}?)ень$/u,
    // Participles: «заблоковано», «видалений», «відкрито».
    /^(\p{L}{3,}?)(?:[оую]ва|[аяе])н(?:о|е|ий|ого|ому|их|им|ими)$/u,
    /^(\p{L}{4,}?)(?:[оую]ва|[аяе])н(?:а|у|і|ою|ої|ій)$/u,
    /^(\p{L}{3,}?)[ияу]т(?:о|е|а|у|і|ий|ого|ому|их|им|ими|ою|ої|ій)$/u,
];

/**
 * The endings of nouns and adjectives, the longest that fits first.
 */
const nominalEnding =
    /^(\p{L}{3,}?)(?:ами|ями|ими|ого|ому|ові|еві|єві|ією|ах|ях|ам|ям|ом|ем|єм|ів|їв|ев|ей|ою|ею|єю|ої|ий|ій|ії|ію|ія|их|им|ім|[аяоеєиіїуюьй])$/u;

/**
 * Finds the common part of the forms of a Ukrainian word.
 * @param word The word in lower case without apostrophes.
 * @returns The stem.
 */
function ukrainianStem(word: string): string {
    const whole = wholeStems.exec(word);
    if (whole) {
        return whole[0];
    }

    // «рівень» loses its vowel in every other form: «рівня», «рівні».
    let stem = word === "рівень" ? "рівня" : word.replace(/^(\p{L}{4,})(?:ся|сь)$/u, "$1");

    let verbal: string | undefined;
    for (const ending of verbalEndings) {
        const found = ending.exec(stem)?.[1];
        if (found !== undefined && (verbal === undefined || found.length < verbal.length)) {
            verbal = found;
        }
    }

    // «сторінок» is a form of «сторінка»; «заблок-ований» is no noun.
    stem = verbal ?? (nominalEnding.exec(stem)?.[1] ?? stem).replace(/^(\p{L}{4,})ок$/u, "$1к");
    return (
        stem
            // «пристро-їв» and «пристр-ою».
            .replace(/^(\p{L}{4,})[аеиіоуяюєї]$/u, "$1")
            // «публікація» and «публікувати».
            .replace(/^(\p{L}{3,})ац$/u, "$1")
            // «сторінці» and «сторінка».
            .replace(/ц$/u, "к")
            // «повідомлення» and «повідомити», «погодження» and «погодити», «запрошення» and «запросити».
            .replace(/([бпвмф])л$/u, "$1")
            .replace(/дж$/u, "д")
            .replace(/щ$/u, "ст")
            .replace(/ш$/u, "с")
            // «вхід» and «входу», «дозвіл» and «дозволу».
            .replace(/і([^аеиіоуяюєї]+)$/u, "о$1")
    );
}

/**
 * Finds the common part of the forms of an English word.
 * @param word The word in lower case without apostrophes.
 * @returns The stem.
 */
function englishStem(word: string): string {
    let stem = word
        .replace(/ie[sd]$/, "y")
        .replace(/(ss|x|z|ch|sh)es$/, "$1")
        .replace(/([^sui])s$/, "$1");
    // What is left of these would be another word: "new", "not", "them".
    if (word === "news" || stem === "note" || stem === "theme") {
        return word === "news" ? word : stem;
    }

    stem = stem.replace(/^([a-z]*[aeiouy][a-z]*)(?:ing|ed)$/, (whole: string, rest: string) => (rest.length >= 3 ? rest : whole));
    return (
        stem
            // «deletion» and «delete», «activation» and «active», «signature» and «sign», «verification» and «verify».
            .replace(/^([a-z]{3,}[st])ion$/, "$1")
            .replace(/^([a-z]{3,})e$/, "$1")
            .replace(/^([a-z]{4,})atur$/, "$1")
            .replace(/^([a-z]{5,})at$/, "$1")
            .replace(/ific$/, "ifi")
            .replace(/^([a-z]{2,})y$/, "$1i")
            // «cancelled» and «cancel».
            .replace(/^([a-z]{2,})([bdfglmnprt])\2$/, "$1$2")
    );
}

/**
 * Finds the common part of the forms of a word, by its alphabet: the manual mixes Ukrainian words with English names.
 * @param word The word as {@link wordKey} gives it.
 * @returns The stem; the word itself when it is short, says nothing («мені» is no form of «меню») or is of another alphabet.
 */
export function stemOf(word: string): string {
    if (word.length < shortestStemmed || isStopWord(word)) {
        return word;
    }

    if (/^[а-яіїєґ]+$/u.test(word)) {
        return ukrainianStem(word);
    }

    return /^[a-z]+$/.test(word) ? englishStem(word) : word;
}

/**
 * Brings text to a comparable form: lower case, one kind of apostrophe, single spaces.
 * @param text The text.
 * @param locale The language.
 * @returns The normalized text (the same length as the input, so positions stay valid).
 */
export function normalize(text: string, locale: string): string {
    return text
        .toLocaleLowerCase(locale)
        .replace(/[’‘ʼ`′]/gu, "'")
        .replace(/\s/gu, " ");
}

/**
 * A word of a text with its place.
 */
export interface Token {
    /** The word to compare: in lower case, without apostrophes («пам'ять» is often typed «память»). */
    readonly key: string;
    /** Where it starts in the text. */
    readonly start: number;
    /** Where it ends. */
    readonly end: number;
}

/**
 * Splits a text into words: letters and digits, an apostrophe only inside a word. A hyphen or a dot ends a word, so
 * «key-6.dat» is three.
 * @param normalized The text as {@link normalize} gives it.
 * @returns The words in order.
 */
export function tokensOf(normalized: string): Token[] {
    return [...normalized.matchAll(/[\p{L}\p{N}]+(?:'[\p{L}\p{N}]+)*/gu)].map((match) => ({
        key: match[0].replaceAll("'", ""),
        start: match.index,
        end: match.index + match[0].length,
    }));
}

/**
 * Words people type and the words the manual uses for the same thing (one or several words each).
 */
interface SynonymGroup {
    /** What people type. */
    readonly typed: readonly string[];
    /** What the manual says; a typed word finds these too, never the other way round. */
    readonly used: readonly string[];
}

/**
 * The groups of the Ukrainian manual.
 */
const ukrainianGroups: readonly SynonymGroup[] = [
    // Signing in.
    {
        typed: ["логін", "залогінитися", "авторизація", "авторизуватися", "увійти", "ввійти", "зайти", "вхід"],
        used: ["вхід", "увійти"],
    },
    { typed: ["вийти", "вихід", "вилогінитися", "розлогінитися"], used: ["вихід", "вийти"] },
    {
        typed: ["не пам'ятаю", "відновити пароль", "відновлення пароля", "новий пароль", "загубив пароль"],
        used: ["забули", "скинути пароль", "скидання пароля"],
    },
    { typed: ["скинути", "скидання"], used: ["скинути", "скидання"] },
    {
        typed: [
            "телефон",
            "смартфон",
            "мобільний",
            "2fa",
            "mfa",
            "totp",
            "authenticator",
            "автентифікація",
            "аутентифікація",
            "аутентифікатор",
            "двофакторна",
            "двоетапна",
        ],
        used: ["автентифікатор", "другий фактор", "2fa"],
    },
    {
        typed: ["passkey", "ключ доступу", "без пароля", "біометрія", "відбиток пальця", "windows hello", "face id", "touch id"],
        used: ["ключ доступу", "passkey"],
    },
    { typed: ["реєстрація", "зареєструватися", "запрошення", "перший вхід"], used: ["активація", "запрошення"] },
    { typed: ["акаунт", "аккаунт", "обліковка"], used: ["обліковий запис"] },
    { typed: ["сесія", "сеанс"], used: ["сеанс"] },
    // Documents and signatures.
    {
        typed: ["кеп", "уеп", "ецп", "електронний підпис", "цифровий підпис"],
        used: ["електронний підпис", "кеп", "уеп", "підписання"],
    },
    {
        typed: ["іпн", "інн", "податковий номер", "податковий код", "ідентифікаційний код", "ідентифікаційний номер"],
        used: ["рнокпп"],
    },
    {
        typed: ["погодити", "погодження", "затвердити", "затвердження", "узгодити", "узгодження", "візувати"],
        used: ["підписати", "маршрут"],
    },
    { typed: ["черга", "черговість", "порядок"], used: ["маршрут", "черга", "порядок"] },
    {
        typed: ["токен", "флешка", "usb", "носій", "захищений носій", "смарт-картка", "апаратний ключ"],
        used: ["токен", "захищений носій", "смарт-картка", "файл ключа"],
    },
    { typed: ["цск", "ацск", "кнедп"], used: ["надавач"] },
    { typed: ["видалити", "стерти", "прибрати", "знищити"], used: ["видалити", "прибрати"] },
    { typed: ["скасувати", "відкликати", "анулювати", "відмінити"], used: ["відкликати", "скасувати"] },
    { typed: ["відмовитися", "відмова", "відхилити"], used: ["відмова", "відхилити"] },
    { typed: ["надіслати", "надсилання", "відправити", "відіслати", "послати"], used: ["надіслати", "надсилання"] },
    { typed: ["скачати", "зберегти файл"], used: ["завантажити"] },
    { typed: ["проєкт", "проект"], used: ["чернетка"] },
    { typed: ["резолюція", "вказівка", "завдання"], used: ["доручення"] },
    { typed: ["тематика"], used: ["тема"] },
    // People and the structure.
    { typed: ["начальник", "керівник", "директор", "шеф", "завідувач"], used: ["керівник"] },
    { typed: ["співробітник", "працівник", "колега", "персонал"], used: ["працівник", "користувач"] },
    { typed: ["відділ", "департамент", "управління", "філія"], used: ["підрозділ"] },
    { typed: ["компанія", "установа", "фірма", "підприємство"], used: ["організація"] },
    // Messages and the support.
    {
        typed: ["лист", "повідомлення", "email", "мейл", "імейл", "пошта", "електронна пошта"],
        used: ["електронна пошта", "лист", "повідомлення"],
    },
    { typed: ["нагадування", "оповіщення", "дзвіночок", "пуш"], used: ["сповіщення"] },
    { typed: ["телеграм", "телеграм бот"], used: ["Telegram"] },
    { typed: ["переписка", "листування", "діалог", "месенджер"], used: ["чат"] },
    { typed: ["оголошення", "стаття"], used: ["новина"] },
    { typed: ["опублікувати"], used: ["публікація"] },
    {
        typed: ["збій", "помилка", "баг", "проблема", "не працює", "не вдається", "не відкривається"],
        used: ["помилка", "не вдалося"],
    },
    {
        typed: ["техпідтримка", "саппорт", "support", "допомога", "тікет", "заявка", "скарга"],
        used: ["звернення до підтримки", "підтримка"],
    },
    // The profile and the look.
    { typed: ["аватар", "аватарка", "фотографія", "світлина", "картинка"], used: ["фото"] },
    { typed: ["тема", "темна", "колір", "кольори", "дизайн", "нічний режим"], used: ["тема", "кольори", "оформлення"] },
    { typed: ["англійська", "english", "переклад"], used: ["мова"] },
    // Administration.
    { typed: ["бан", "забанити", "заблокувати", "блокувати", "звільнити"], used: ["заблокувати", "блокування"] },
    {
        typed: ["технічні роботи", "планові роботи", "профілактика", "техобслуговування", "maintenance"],
        used: ["обслуговування"],
    },
    { typed: ["лог", "логи", "історія змін", "журнал подій", "журнал дій", "аудит"], used: ["журнал аудиту"] },
    { typed: ["вивантажити", "вивантаження", "експорт", "csv"], used: ["експорт", "вивантажити"] },
    { typed: ["excel", "ексель", "xlsx", "завантажити з excel", "масове додавання"], used: ["імпорт", "xlsx"] },
    { typed: ["права", "повноваження", "доступ"], used: ["дозвіл", "роль"] },
];

/**
 * The groups of the English manual.
 */
const englishGroups: readonly SynonymGroup[] = [
    // Signing in.
    { typed: ["login", "log in", "logon", "log on", "authorization", "sign in"], used: ["sign in"] },
    { typed: ["logout", "log out", "logoff", "log off", "sign out"], used: ["sign out"] },
    {
        typed: ["forgot", "forgotten", "forget", "recover password", "restore password", "lost password"],
        used: ["forgot", "forgotten", "reset password", "password reset"],
    },
    {
        typed: ["phone", "smartphone", "mobile", "2fa", "mfa", "totp", "two factor", "authentication"],
        used: ["authenticator", "second factor", "2fa"],
    },
    { typed: ["passkey", "passwordless", "biometrics", "fingerprint", "windows hello", "face id", "touch id"], used: ["passkey"] },
    { typed: ["register", "registration", "sign up", "invite", "first sign in"], used: ["activation", "invitation"] },
    { typed: ["session"], used: ["session"] },
    // Documents and signatures.
    { typed: ["qes", "aes", "electronic signature", "digital signature", "e signature"], used: ["electronic signature", "qes", "signing"] },
    { typed: ["tin", "tax number", "tax code", "taxpayer number", "rnokpp"], used: ["taxpayer id"] },
    { typed: ["approve", "approval", "agree", "endorse"], used: ["sign", "route"] },
    { typed: ["queue", "order", "sequence", "workflow"], used: ["route", "order", "turn"] },
    { typed: ["token", "usb", "flash drive", "smart card", "hardware key"], used: ["token", "smart card", "key file"] },
    { typed: ["ca", "certification authority", "certificate authority"], used: ["provider"] },
    { typed: ["delete", "remove", "erase"], used: ["delete", "remove"] },
    { typed: ["cancel", "withdraw", "recall", "revoke"], used: ["withdraw", "cancel"] },
    { typed: ["reject", "refuse", "refusal", "decline"], used: ["decline", "reject", "refusal"] },
    { typed: ["submit", "send"], used: ["send", "submit"] },
    { typed: ["save file"], used: ["download"] },
    { typed: ["resolution", "task", "instruction"], used: ["assignment"] },
    { typed: ["control", "follow up"], used: ["tracking"] },
    { typed: ["nomenclature", "case", "records schedule"], used: ["file plan", "file"] },
    { typed: ["acquaintance", "familiarization"], used: ["acknowledgement"] },
    // People and the structure.
    { typed: ["boss", "manager", "head", "director", "supervisor", "chief"], used: ["head", "manager"] },
    { typed: ["staff", "employee", "colleague", "worker", "person"], used: ["employee", "user"] },
    { typed: ["department", "division", "branch", "office"], used: ["unit", "department"] },
    { typed: ["company", "institution", "enterprise"], used: ["organization"] },
    // Messages and the support.
    { typed: ["mail", "e mail", "letter", "message"], used: ["email", "message"] },
    { typed: ["alert", "reminder", "bell", "push"], used: ["notification"] },
    { typed: ["conversation", "dialogue", "messenger", "correspondence"], used: ["chat"] },
    { typed: ["announcement", "article", "post"], used: ["news"] },
    {
        typed: ["failure", "error", "bug", "problem", "issue", "not working", "doesn't work", "broken"],
        used: ["error", "problem", "could not"],
    },
    { typed: ["helpdesk", "help desk", "ticket", "complaint", "support"], used: ["request", "support"] },
    // The profile and the look.
    { typed: ["avatar", "picture", "image"], used: ["photo"] },
    { typed: ["theme", "dark", "dark mode", "color", "colour", "appearance"], used: ["theme", "color", "appearance"] },
    { typed: ["ukrainian", "english", "translation"], used: ["language"] },
    // Administration.
    { typed: ["ban", "block", "disable", "dismiss"], used: ["block"] },
    { typed: ["downtime", "outage", "planned work"], used: ["maintenance"] },
    { typed: ["log", "logs", "history", "audit"], used: ["audit log"] },
    { typed: ["export", "csv", "download list"], used: ["export"] },
    { typed: ["excel", "xlsx", "bulk", "upload from excel"], used: ["import", "xlsx"] },
    { typed: ["rights", "access", "privileges"], used: ["permission", "role"] },
];

/**
 * A group with the stems of its phrases, ready to compare.
 */
interface StemmedGroup {
    /** The stems of what people type. */
    readonly typed: readonly (readonly string[])[];
    /** The stems of what the manual says. */
    readonly used: readonly (readonly string[])[];
}

/**
 * Turns the phrases of the groups into stems.
 * @param groups The groups.
 * @param locale The language.
 * @returns The stemmed groups.
 */
function stemGroups(groups: readonly SynonymGroup[], locale: string): StemmedGroup[] {
    const stems = (phrase: string) => tokensOf(normalize(phrase, locale)).map((token) => stemOf(token.key));
    return groups.map((group) => ({ typed: group.typed.map(stems), used: group.used.map(stems) }));
}

/**
 * The stemmed groups by language.
 */
const stemmedGroups = { uk: stemGroups(ukrainianGroups, "uk"), en: stemGroups(englishGroups, "en") };

/**
 * Tells whether a phrase stands at a place of a sequence of stems.
 * @param stems The sequence.
 * @param position The place.
 * @param phrase The stems of the phrase.
 * @returns Whether every word of it follows there.
 */
function standsAt(stems: readonly string[], position: number, phrase: readonly string[]): boolean {
    return phrase.every((stem, offset) => stems[position + offset] === stem);
}

/**
 * Finds the words of the manual for what a person typed: for each word of the query, the phrases that may stand in the
 * text instead of it («не працює» → «помилка» for both of its words).
 * @param stems The stems of the query's words in order, the stop words too.
 * @param locale The language of the manual.
 * @returns The phrases (their stems) by the position of the word.
 */
export function synonymsOf(stems: readonly string[], locale: string): readonly (readonly (readonly string[])[])[] {
    const found = stems.map(() => new Map<string, readonly string[]>());
    for (const group of locale === "en" ? stemmedGroups.en : stemmedGroups.uk) {
        for (const typed of group.typed) {
            for (let position = 0; position + typed.length <= stems.length; position++) {
                if (!standsAt(stems, position, typed)) {
                    continue;
                }

                const others = group.used.filter((used) => used.join(" ") !== typed.join(" "));
                for (const phrases of found.slice(position, position + typed.length)) {
                    others.forEach((phrase) => phrases.set(phrase.join(" "), phrase));
                }
            }
        }
    }

    return found.map((phrases) => [...phrases.values()]);
}

/**
 * How many letters of a word may be mistyped.
 * @param word The word.
 * @returns None under four letters, one up to seven, two from eight.
 */
export function allowedMistakes(word: string): number {
    if (word.length < 4 || !/^\p{L}+$/u.test(word)) {
        return 0;
    }

    return word.length < 8 ? 1 : 2;
}

/**
 * Counts the mistakes between two words: a letter left out, added or replaced, or two neighbours swapped
 * (Damerau–Levenshtein, optimal string alignment).
 * @param a One word.
 * @param b The other word.
 * @param limit The most mistakes of interest.
 * @returns The number of mistakes; `limit + 1` for any number above the limit.
 */
export function mistakesBetween(a: string, b: string, limit: number): number {
    if (Math.abs(a.length - b.length) > limit) {
        return limit + 1;
    }

    let beforePrevious: number[] = [];
    let previous = Array.from({ length: b.length + 1 }, (_, column) => column);
    for (let row = 1; row <= a.length; row++) {
        const current = [row];
        let least = row;
        for (let column = 1; column <= b.length; column++) {
            const replaced = (previous[column - 1] ?? 0) + (a[row - 1] === b[column - 1] ? 0 : 1);
            let cost = Math.min(replaced, (previous[column] ?? 0) + 1, (current[column - 1] ?? 0) + 1);
            if (row > 1 && column > 1 && a[row - 1] === b[column - 2] && a[row - 2] === b[column - 1]) {
                cost = Math.min(cost, (beforePrevious[column - 2] ?? 0) + 1);
            }

            current.push(cost);
            least = Math.min(least, cost);
        }

        if (least > limit) {
            return limit + 1;
        }

        beforePrevious = previous;
        previous = current;
    }

    return Math.min(previous[b.length] ?? limit + 1, limit + 1);
}
