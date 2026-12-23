import { describe, expect, it } from "vitest";
import { headingId, headingIds, indexManual, readPage, searchManual, type SearchDocument, type SnippetPart } from "./search";

/**
 * A few pages of the manual for the search, in reading order; the page of a chapter comes last.
 */
const pages: SearchDocument[] = [
    {
        id: "documents-sign",
        chapter: "Документи",
        title: "Підписання документа",
        summary: "Як підписати документ своїм ключем.",
        headings: [{ id: "черговість", text: "Черговість підписантів" }],
        text: "Щоб підписати документ, відкрийте його картку й натисніть «Підписати». Особистий ключ key-6.dat зчитується лише в браузері і ніколи його не залишає, а пароль до нього не бачить ніхто. Черговість підписантів Кожен підписує у свою чергу, а після останнього підпису автор отримує сповіщення про завершення.",
    },
    {
        id: "documents-create",
        chapter: "Документи",
        title: "Створення документа",
        summary: "Як додати файл і надіслати його.",
        headings: [
            { id: "маршрут-підписання", text: "Маршрут підписання", end: 78 },
            { id: "вкладення", text: "Вкладення", end: 131 },
        ],
        text: "Натисніть «Новий документ», заповніть назву й додайте файл. Маршрут підписання Оберіть людей, які мають підписати. Вкладення Додайте PDF.",
    },
    {
        id: "account-recovery",
        chapter: "Вхід",
        title: "Вхід за резервним кодом",
        summary: "Як увійти, коли телефону немає під рукою.",
        headings: [],
        text: "Введіть один із кодів, які Ви зберегли. Застосунок-автентифікатор для цього не потрібен. Немає зв’язку? Зачекайте.",
    },
    {
        id: "account-password",
        chapter: "Вхід",
        title: "Зміна пароля",
        summary: "Яким має бути пароль.",
        headings: [],
        text: "Якщо сталася помилка, спробуйте ще раз.",
    },
    {
        id: "chats-start",
        chapter: "Чати",
        title: "Початок розмови",
        summary: "Як написати колезі.",
        headings: [],
        text: "Знайдіть колегу за прізвищем і напишіть йому. Документ можна переслати як файл. Його бачать лише учасники.",
    },
    {
        id: "documents",
        isChapter: true,
        chapter: "",
        title: "Документи",
        summary: "Усе про документи.",
        headings: [],
        text: "Підписання документа · Створення документа",
    },
];

/**
 * The index of {@link pages}.
 */
const index = indexManual(pages, "uk");

/**
 * The pages a query finds.
 * @param query The query.
 * @returns Their identifiers in order.
 */
function idsOf(query: string): string[] {
    return searchManual(index, query).hits.map((hit) => hit.id);
}

/**
 * The text of a snippet with the matched words in brackets.
 * @param parts The pieces.
 * @returns The text.
 */
function shown(parts: readonly SnippetPart[] | undefined): string {
    return (parts ?? []).map((part) => (part.match ? `[${part.text}]` : part.text)).join("");
}

describe("searchManual: what is found", () => {
    it("finds nothing for an empty or too short query", () => {
        expect(searchManual(index, "")).toEqual({ hits: [], total: 0, corrected: null });
        expect(idsOf("п")).toEqual([]);
        expect(idsOf("  ? ")).toEqual([]);
    });

    it("needs every word of the query on the page", () => {
        expect(idsOf("підписати колегу")).toEqual([]);
        expect(idsOf("колегу прізвищем")).toEqual(["chats-start"]);
    });

    it("finds every form of a word, in any case", () => {
        expect(idsOf("ПІДПИСАМИ")[0]).toBe("documents-sign");
        expect(idsOf("паролями")).toContain("account-password");
        expect(idsOf("резервні коди")).toEqual(["account-recovery"]);
    });

    it("finds a word by its beginning while it is being typed", () => {
        expect(idsOf("резер")).toEqual(["account-recovery"]);
        expect(idsOf("документ прізв")).toEqual(["chats-start"]);
    });

    it("finds codes and file names as they are written", () => {
        expect(idsOf("key-6.dat")).toEqual(["documents-sign"]);
        expect(idsOf("pdf")).toEqual(["documents-create"]);
    });

    it("finds a part of a word only when nothing else fits", () => {
        expect(idsOf("звищем")).toEqual(["chats-start"]);
        expect(idsOf("ароль")).toContain("account-password");
        expect(idsOf("кодом")).toEqual(["account-recovery"]);
    });

    it.each(["зв'язок", "зв’язок", "звʼязок", "звязок"])("reads the apostrophe of «%s» in any way", (query) => {
        expect(idsOf(query)).toEqual(["account-recovery"]);
    });

    it("finds a page by the words people use instead of its own", () => {
        expect(idsOf("логін")[0]).toBe("account-recovery");
        expect(idsOf("смартфон")).toEqual(["account-recovery"]);
        expect(idsOf("не працює")).toEqual(["account-password"]);
        expect(idsOf("погодити документ")[0]).toBe("documents-sign");
    });

    it("ignores the words without a meaning, unless there are no others", () => {
        expect(idsOf("як підписати документ")).toEqual(idsOf("підписати документ"));
        expect(idsOf("хто бачить").length).toBeGreaterThan(0);
        expect(idsOf("ніхто").length).toBeGreaterThan(0);
        expect(idsOf("лише в")).toEqual(idsOf("лише"));
        expect(idsOf("як").length).toBeGreaterThan(0);
    });
});

describe("searchManual: misspelt words", () => {
    it("corrects a word the manual does not have and says so", () => {
        const found = searchManual(index, "Підпсати докумнт");
        expect(found.corrected).toBe("підписати документ");
        expect(found.hits[0]?.id).toBe("documents-sign");
    });

    it("keeps the rest of the query as it was typed", () => {
        expect(searchManual(index, "Файл  маршурт").corrected).toBe("Файл  маршрут");
    });

    it("takes a query with matches as it is, and never guesses short words", () => {
        expect(searchManual(index, "документ").corrected).toBeNull();
        expect(searchManual(index, "чвт")).toEqual({ hits: [], total: 0, corrected: null });
        expect(searchManual(index, "ґґґґ неіснуюче").total).toBe(0);
    });
});

describe("searchManual: the order", () => {
    it("puts titles first, then subheadings, then the text", () => {
        expect(idsOf("підписати")).toEqual(["documents-sign", "documents-create", "documents"]);
        const ids = idsOf("файл");
        expect(ids[0]).toBe("documents-create");
        const documents = idsOf("документ");
        expect(documents.slice(0, 2)).toEqual(["documents-sign", "documents-create"]);
        expect(documents.at(-1)).toBe("chats-start");
    });

    it("puts the page with every word in its title first", () => {
        expect(idsOf("підписання документа")[0]).toBe("documents-sign");
        expect(idsOf("документ створення")[0]).toBe("documents-create");
    });

    it("prefers the query word for word", () => {
        const texts = indexManual(
            [
                { id: "apart", chapter: "", title: "Перша", summary: "", headings: [], text: "Нові правила і коди доступу." },
                { id: "together", chapter: "", title: "Друга", summary: "", headings: [], text: "Коди та нові коди доступу." },
            ],
            "uk",
        );
        expect(searchManual(texts, "нові коди").hits.map((hit) => hit.id)).toEqual(["together", "apart"]);
    });

    it("leaves the page of a chapter behind its topics", () => {
        const { hits } = searchManual(index, "документи");
        expect(hits.map((hit) => hit.id).indexOf("documents")).toBeGreaterThan(1);
        expect(hits.find((hit) => hit.id === "documents")?.isChapter).toBe(true);
    });

    it("keeps the reading order of equal pages and answers alike every time", () => {
        const same = indexManual(
            ["b", "a", "c"].map((id) => ({ id, chapter: "", title: "Сторінка", summary: "", headings: [], text: "Однаковий текст." })),
            "uk",
        );
        expect(searchManual(same, "текст").hits.map((hit) => hit.id)).toEqual(["b", "a", "c"]);
        expect(searchManual(same, "текст")).toEqual(searchManual(same, "текст"));
    });

    it("returns at most the given number of results and counts them all", () => {
        const found = searchManual(index, "документ", 1);
        expect(found.hits).toHaveLength(1);
        expect(found.total).toBe(4);
    });
});

describe("searchManual: what a result shows", () => {
    it("leads to the subheading that has what the title lacks, with the text under it", () => {
        const hit = searchManual(index, "маршрут").hits.find(({ id }) => id === "documents-create");
        expect(hit?.heading).toEqual({ id: "маршрут-підписання", text: "Маршрут підписання" });
        expect(shown(hit?.snippet)).toMatch(/^Оберіть людей, які мають підписати\./);
        expect(shown(hit?.snippet)).not.toContain("PDF");
    });

    it("leads to the top of a page whose title says it", () => {
        expect(searchManual(index, "підписання").hits[0]?.heading).toBeUndefined();
    });

    it("marks every form of every word", () => {
        expect(shown(searchManual(index, "підписувати документи").hits[0]?.snippet)).toBe("Як [підписати] [документ] своїм ключем.");
    });

    it("cuts the text around the match at whole words", () => {
        const snippet = shown(searchManual(index, "браузер").hits[0]?.snippet);
        expect(snippet).toMatch(/^…\S/);
        expect(snippet).toContain("[браузері]");
        expect(snippet.endsWith("…")).toBe(true);
    });

    it("shows the summary when the words stand only in the title", () => {
        expect(shown(searchManual(index, "зміна").hits[0]?.snippet)).toBe("Яким має бути пароль.");
    });

    it("keeps the text itself unchanged", () => {
        const hit = searchManual(index, "зачекайте").hits[0];
        const text = (hit?.snippet ?? []).map((part) => part.text).join("");
        expect(pages[2]?.text).toContain(text.replaceAll("…", ""));
    });
});

describe("searchManual in English", () => {
    const english = indexManual(
        [
            {
                id: "sign",
                chapter: "Documents",
                title: "Signing a document",
                summary: "How to sign with your key.",
                headings: [],
                text: "Open the document and click Sign. Your signature appears on the card.",
            },
            {
                id: "structure",
                chapter: "Structure",
                title: "The page of a unit",
                summary: "Its head and staff.",
                headings: [],
                text: "The head of the unit comes first.",
            },
        ],
        "en",
    );

    it("finds forms, other names and misspelt words", () => {
        expect(searchManual(english, "how to sign documents").hits[0]?.id).toBe("sign");
        expect(searchManual(english, "signed").hits.map((hit) => hit.id)).toEqual(["sign"]);
        expect(searchManual(english, "boss").hits.map((hit) => hit.id)).toEqual(["structure"]);
        expect(searchManual(english, "docment").corrected).toBe("document");
    });
});

describe("headingId", () => {
    it("keeps letters of any alphabet and joins words with dashes", () => {
        expect(headingId("Черговість підписантів")).toBe("черговість-підписантів");
        expect(headingId("Step 2: sign!")).toBe("step-2-sign");
        expect(headingId("!!!")).toBe("section");
    });

    it("numbers the repeated ones of a page", () => {
        expect(headingIds(["Кроки", "Кроки", "Далі", "Кроки"])).toEqual(["кроки", "кроки-2", "далі", "кроки-3"]);
    });
});

describe("readPage", () => {
    it("reads the text block by block without the links to other pages, and knows where each section begins", () => {
        const page = document.createElement("div");
        page.innerHTML =
            "<p>Перший <b>абзац</b>.</p><h2>Кроки</h2><ol><li>Один</li><li>Два</li></ol>" +
            "<table><caption>Назва</caption><tbody><tr><td>А</td><td>Б</td></tr></tbody></table>" +
            "<p data-search-skip>Зайве</p><nav><p>Дивіться також</p></nav>";

        const { text, headings } = readPage(page);
        expect(text).toBe("Перший абзац. Кроки Один Два А Б");
        expect(headings).toEqual([{ id: "кроки", text: "Кроки", end: 19 }]);
        expect(text.slice(headings[0]?.end)).toBe(" Один Два А Б");
    });
});
