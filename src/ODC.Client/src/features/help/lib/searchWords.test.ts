import { describe, expect, it } from "vitest";
import { allowedMistakes, isStopWord, mistakesBetween, normalize, stemOf, synonymsOf, tokensOf } from "./searchWords";

/**
 * The different stems of a few words.
 * @param words The words, separated by spaces.
 * @returns The stems, each once.
 */
function stemsOf(words: string): string[] {
    return [...new Set(words.split(" ").map(stemOf))];
}

/**
 * The words of the manual a query leads to.
 * @param query The query.
 * @param locale The language.
 * @returns The stems of the phrases for each word of the query.
 */
function synonymsFor(query: string, locale: string): string[][] {
    const stems = tokensOf(normalize(query, locale)).map((token) => stemOf(token.key));
    return synonymsOf(stems, locale).map((phrases) => phrases.map((phrase) => phrase.join(" ")));
}

describe("stemOf", () => {
    it.each([
        "підписати підписання підпису підписує підписано підписаний підписів підписали підписанні",
        "документ документи документа документів документами",
        "видалити видалення видаляти видалено видаліть видалень",
        "пароль пароля паролі паролем паролів",
        "забули забув забути забутий",
        "роль ролі ролей ролями",
        "вхід входу входи входити",
        "дозвіл дозволу дозволів",
        "сторінка сторінки сторінок сторінці",
        "повідомлення повідомлень повідомити",
        "погодити погодження погоджено",
        "запросити запрошення запрошень",
        "публікація публікації публікувати",
        "пристрій пристрою пристрої пристроїв",
        "відмова відмови відмовитися відмовитись",
        "маршрут маршрути маршрутом",
        "рівень рівня рівні рівнів",
        "завантажити завантаження завантажте",
        "сертифікат сертифікати сертифікатів",
        "система системи систем",
        "sign signs signed signing signature",
        "delete deletes deleted deleting deletion",
        "activate activated activation",
        "copy copies",
        "cancel cancels cancelled",
        "verify verified verification",
        "route routes routing",
        "invite invited invitation invitations",
    ])("brings the forms together: %s", (words) => {
        expect(stemsOf(words)).toHaveLength(1);
    });

    it.each(["пароль роль", "новий новина", "форма формат", "меню мені", "news new", "note not", "theme them"])(
        "keeps different words apart: %s",
        (words) => {
            expect(stemsOf(words)).toHaveLength(2);
        },
    );

    it("keeps an English word whose ending is most of it", () => {
        // «being» is not «be» + ing for the search: what would be left is too short to be a stem.
        expect(stemOf("being")).not.toBe("be");
        expect(stemOf("using")).not.toBe("us");
        expect(stemOf("news")).toBe("news");
        expect(stemOf("notes")).toBe(stemOf("note"));
        expect(stemOf("themes")).toBe(stemOf("theme"));
    });

    it("leaves short words, codes and names alone", () => {
        expect(["чат", "2fa", "p7s", "dat"].map(stemOf)).toEqual(["чат", "2fa", "p7s", "dat"]);
    });
});

describe("tokensOf", () => {
    it("splits a text into words with their places", () => {
        expect(tokensOf("файл key-6.dat")).toEqual([
            { key: "файл", start: 0, end: 4 },
            { key: "key", start: 5, end: 8 },
            { key: "6", start: 9, end: 10 },
            { key: "dat", start: 11, end: 14 },
        ]);
    });

    it("reads every apostrophe alike, and a word without it too", () => {
        const keys = ["зв'язок", "зв’язок", "звʼязок", "зв`язок", "звязок"].map((word) => tokensOf(normalize(word, "uk"))[0]?.key);
        expect(new Set(keys)).toEqual(new Set(["звязок"]));
    });
});

describe("normalize", () => {
    it("treats every apostrophe alike and keeps the length", () => {
        expect(normalize("Ім’я Ім`я Імʼя", "uk")).toBe("ім'я ім'я ім'я");
        expect(normalize("Ім’я", "uk")).toHaveLength(4);
    });
});

describe("isStopWord", () => {
    it("knows the words that say nothing in both languages", () => {
        expect(["як", "що", "не", "у", "how", "to", "the"].every(isStopWord)).toBe(true);
        expect(["підпис", "вхід", "sign", "route"].some(isStopWord)).toBe(false);
    });
});

describe("synonymsOf", () => {
    it.each([
        ["логін", "вхід"],
        ["іпн", "рнокпп"],
        ["податковий номер", "рнокпп"],
        ["погодити", "маршрут"],
        ["начальник", "керівник"],
        ["ецп", "електронний підпис"],
        ["флешка", "токен"],
        ["passkey", "ключ доступу"],
        ["логи", "журнал аудиту"],
        ["не працює", "помилка"],
        ["завантажити з Excel", "імпорт"],
        ["світлина", "фото"],
    ])("leads from «%s» to «%s»", (typed, used) => {
        const wanted = tokensOf(normalize(used, "uk"))
            .map((token) => stemOf(token.key))
            .join(" ");
        const found = synonymsFor(typed, "uk");
        expect(found.length).toBeGreaterThan(0);
        expect(found.every((phrases) => phrases.includes(wanted))).toBe(true);
    });

    it("works in English and never offers a word for itself", () => {
        expect(synonymsFor("boss", "en")).toEqual([["head", "manager"]]);
        expect(synonymsFor("керівники", "uk")).toEqual([[]]);
        expect(synonymsFor("tax number", "en")).toEqual([["taxpayer id"], ["taxpayer id"]]);
    });

    it("needs a phrase whole", () => {
        expect(synonymsFor("номер", "uk")).toEqual([[]]);
    });
});

describe("mistakes", () => {
    it("allows none in short words and codes, one up to seven letters, two from eight", () => {
        expect(["код", "2faa", "вхід", "маршрут", "документ"].map(allowedMistakes)).toEqual([0, 0, 1, 1, 2]);
    });

    it("counts letters left out, added, replaced and swapped", () => {
        expect(mistakesBetween("докумет", "документ", 2)).toBe(1);
        expect(mistakesBetween("доокумент", "документ", 2)).toBe(1);
        expect(mistakesBetween("дакумент", "документ", 2)).toBe(1);
        expect(mistakesBetween("докумнет", "документ", 2)).toBe(1);
        expect(mistakesBetween("документ", "документ", 2)).toBe(0);
    });

    it("takes two words of very different lengths for different at once", () => {
        expect(mistakesBetween("код", "кодування", 1)).toBe(2);
        expect(mistakesBetween("", "", 2)).toBe(0);
        expect(mistakesBetween("ab", "ba", 1)).toBe(1);
        expect(allowedMistakes("код1234")).toBe(0);
    });

    it("stops above the limit", () => {
        expect(mistakesBetween("чат", "документ", 2)).toBe(3);
        expect(mistakesBetween("підпис", "маршру", 1)).toBe(2);
    });
});
