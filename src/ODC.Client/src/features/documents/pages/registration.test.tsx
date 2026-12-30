import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it } from "vitest";
import { captureDownloads } from "@/test/downloads";
import { makePage, makeUser, type Schemas } from "@/test/factories";
import { exportAs } from "@/test/jobs";
import { navigatedTo, renderPage } from "@/test/render";
import { file, mockApi, problem } from "@/test/server";
import { chooseOption } from "@/test/signing";
import { Permissions } from "@/shared/session/session";
import { answerQuestion, makeCapture, makeCapturedValue, makeJournal, makeTypeOption } from "@/features/documents/testing/helpers";
import { IncomingDocumentPage } from "./IncomingDocumentPage";
import { JournalBookPage } from "./JournalBookPage";
import { JournalEditorPage } from "./JournalEditorPage";
import { JournalsAdminPage } from "./JournalsAdminPage";
import { RegistrationJournalsPage } from "./RegistrationJournalsPage";

/**
 * A line of the book of incoming documents.
 * @param changes What differs.
 * @returns The line.
 */
function makeEntry(changes: Partial<Schemas["JournalEntryDto"]> = {}): Schemas["JournalEntryDto"] {
    return {
        id: "2026-2",
        index: "ВХ-2026/000002",
        registeredOn: "2026-11-05",
        isWithheld: false,
        documentId: "doc-2",
        title: "Лист",
        summary: "Про постачання",
        correspondent: "ТОВ «Промінь»",
        correspondentNumber: "55-А",
        correspondentDate: "2026-11-03",
        way: "Post",
        status: "Draft",
        registrar: "Коваленко Марія",
        destructionAct: null,
        ...changes,
    };
}

/** A line of a document the reader does not see. */
const withheld = makeEntry({
    id: "2026-1",
    index: "ВХ-2026/000001",
    isWithheld: true,
    documentId: null,
    title: null,
    summary: null,
    correspondent: null,
    correspondentNumber: null,
    correspondentDate: null,
    way: null,
    status: null,
    registrar: null,
});

describe("JournalBookPage", () => {
    /**
     * Opens the book of incoming documents.
     * @param query The filters of the address.
     * @returns The page.
     */
    function renderBook(query = "") {
        mockApi("get", "/api/v1/registration-journals", [makeJournal()]);
        return renderPage(<JournalBookPage />, { path: "/documents/journals/:id", url: `/documents/journals/j-in${query}` });
    }

    it("shows every index and withholds the documents the reader does not see", async () => {
        const calls = mockApi("get", "/api/v1/registration-journals/{id}/entries", makePage([makeEntry(), withheld]));
        const { user } = renderBook("?search=55&from=2026-11-01");

        expect(await screen.findByRole("link", { name: "ВХ-2026/000002" })).toHaveAttribute("href", "/documents/doc-2");
        const hidden = screen.getByText("ВХ-2026/000001").closest("tr") as HTMLElement;
        expect(within(hidden).queryByRole("link")).not.toBeInTheDocument();
        expect(within(hidden).getByText("Немає доступу до документа")).toBeInTheDocument();
        expect(calls[0]?.query.get("Search")).toBe("55");
        expect(calls[0]?.query.get("From")).toBe("2026-11-01");
        expect(screen.getByRole("link", { name: "Зареєструвати вхідний" })).toHaveAttribute("href", "/documents/incoming/new");

        await user.click(within(hidden).getByText("Немає доступу до документа"));
        const row = screen.getByRole("link", { name: "ВХ-2026/000002" }).closest("tr") as HTMLElement;
        await user.click(within(row).getAllByRole("cell").at(-1) as HTMLElement);
        expect(await navigatedTo()).toBe("/documents/doc-2");
    });

    it("keeps the days and the correspondent in the panel, a chip for each", async () => {
        const calls = mockApi("get", "/api/v1/registration-journals/{id}/entries", makePage([makeEntry()]));
        const { user } = renderBook("?search=55&from=2026-11-01&correspondent=Промінь");
        await screen.findByRole("link", { name: "ВХ-2026/000002" });

        expect(screen.getByText("Знайдено: 1")).toBeInTheDocument();
        expect(screen.queryByRole("textbox", { name: "Зареєстровано від" })).not.toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Фільтри (2)" }));
        expect(screen.getByRole("textbox", { name: "Зареєстровано від" })).toHaveValue("01.11.2026");
        expect(screen.getByRole("searchbox", { name: "Кореспондент" })).toHaveValue("Промінь");

        await user.click(screen.getByRole("button", { name: "Прибрати фільтр: Зареєстровано від: 01.11.2026" }));
        await waitFor(() => expect(calls.at(-1)?.query.get("From")).toBeNull());
        expect(calls.at(-1)?.query.get("Correspondent")).toBe("Промінь");

        await user.click(screen.getByRole("button", { name: "Скинути все" }));
        await waitFor(() => expect(calls.at(-1)?.query.get("Correspondent")).toBeNull());
        expect(calls.at(-1)?.query.get("Search")).toBeNull();
        expect(screen.queryByText(/^Знайдено/)).not.toBeInTheDocument();
    });

    it("shows the latest ten lines first and sorts by every column", async () => {
        const calls = mockApi("get", "/api/v1/registration-journals/{id}/entries", makePage([makeEntry()]));
        const { user } = renderBook();
        await screen.findByRole("link", { name: "ВХ-2026/000002" });
        expect(calls[0]?.query.get("PageSize")).toBe("10");
        expect(calls[0]?.query.get("SortBy")).toBeNull();
        expect(calls[0]?.query.get("Descending")).toBe("true");

        for (const [heading, key] of [
            ["Індекс", "index"],
            ["Дата реєстрації", "day"],
            ["Кореспондент", "correspondent"],
            ["Короткий зміст", "summary"],
            ["Статус", "status"],
            ["Зареєстровано", "registrar"],
        ] as const) {
            await user.click(within(await screen.findByRole("columnheader", { name: heading })).getByRole("button"));
            await waitFor(() => expect(calls.at(-1)?.query.get("SortBy")).toBe(key));
            expect(calls.at(-1)?.query.get("Descending")).toBe("false");
        }
    });

    it("exports the book with its filters", async () => {
        const saved = captureDownloads();
        mockApi("get", "/api/v1/registration-journals/{id}/entries", makePage([makeEntry()]));
        const calls = mockApi("post", "/api/v1/registration-journals/{id}/exports", () => file("journal-IN.csv"));
        const { user } = renderBook("?search=55");

        await exportAs(user, "CSV");

        await waitFor(() => expect(calls).toHaveLength(1));
        expect(calls[0]?.body).toEqual({ format: "Csv", search: "55" });
        await waitFor(() => expect(saved).toHaveLength(1));
    });

    it("tells nothing of a journal the reader has no access to", async () => {
        mockApi("get", "/api/v1/registration-journals", [makeJournal({ canRead: false })]);
        renderPage(<JournalBookPage />, { path: "/documents/journals/:id", url: "/documents/journals/j-in" });

        expect(await screen.findByText("Журнал не знайдено")).toBeInTheDocument();
    });

    it("narrows the book by what is typed and takes each filter off by its chip", async () => {
        const calls = mockApi("get", "/api/v1/registration-journals/{id}/entries", makePage([makeEntry()]));
        const { user } = renderBook();
        await screen.findByRole("link", { name: "ВХ-2026/000002" });

        await user.type(screen.getByRole("searchbox", { name: "Індекс, назва або зміст" }), "лист");
        await waitFor(() => expect(calls.at(-1)?.query.get("Search")).toBe("лист"));
        await user.click(screen.getByRole("button", { name: "Фільтри" }));
        for (const [label, day] of [
            ["Зареєстровано від", "01.11.2026"],
            ["Зареєстровано до", "30.11.2026"],
        ] as const) {
            const field = screen.getByRole("textbox", { name: label });
            fireEvent.change(field, { target: { value: day } });
            fireEvent.blur(field);
        }
        await user.type(screen.getByRole("searchbox", { name: "Кореспондент" }), "Промінь");
        await waitFor(() => expect(calls.at(-1)?.query.get("Correspondent")).toBe("Промінь"));
        expect(calls.at(-1)?.query.get("From")).toBe("2026-11-01");
        expect(calls.at(-1)?.query.get("To")).toBe("2026-11-30");

        await user.click(screen.getByRole("button", { name: "Прибрати фільтр: Зареєстровано до: 30.11.2026" }));
        await waitFor(() => expect(calls.at(-1)?.query.get("To")).toBeNull());
        await user.click(screen.getByRole("button", { name: "Прибрати фільтр: Кореспондент: Промінь" }));
        await waitFor(() => expect(calls.at(-1)?.query.get("Correspondent")).toBeNull());
        expect(calls.at(-1)?.query.get("Search")).toBe("лист");
    });
});

describe("IncomingDocumentPage", () => {
    beforeEach(() => {
        mockApi("post", "/api/v1/incoming-documents/readings", makeCapture());
        mockApi("get", "/api/v1/document-types", [makeTypeOption("type-1", "Лист")]);
        mockApi("get", "/api/v1/counterparties/options", []);
        mockApi("get", "/api/v1/incoming-documents/options", {
            units: [
                { id: "u-1", name: "Канцелярія", code: "OFFICE", isOrganization: false, depth: 0 },
                { id: "u-2", name: "Відділ кадрів", code: "HR", isOrganization: false, depth: 0 },
            ],
            journals: [
                { id: "j-in", name: "Вхідні документи", unitIds: [] },
                { id: "j-hr", name: "Вхідні кадри", unitIds: ["u-2"] },
            ],
        });
    });

    /**
     * Fills the form in as far as the server needs.
     * @returns The page.
     */
    async function fillIn() {
        const page = renderPage(<IncomingDocumentPage />, { path: "/documents/incoming/new", url: "/documents/incoming/new?journal=j-hr" });
        await screen.findByRole("heading", { name: "Вхідний документ" });
        await page.user.upload(
            document.querySelector('input[type="file"]') as HTMLInputElement,
            new File(["%PDF"], "Letter.pdf", { type: "application/pdf" }),
        );
        await chooseOption(page.user, "Вид документа", "Лист");
        await page.user.type(screen.getByRole("textbox", { name: /^Кореспондент/ }), "ТОВ «Промінь»");
        return page;
    }

    it("asks for the correspondent before anything is sent", async () => {
        const sent = mockApi("post", "/api/v1/incoming-documents", { id: "doc-9" });
        const { user } = renderPage(<IncomingDocumentPage />, { path: "/documents/incoming/new" });

        await user.click(await screen.findByRole("button", { name: "Зареєструвати" }));

        expect(await screen.findByText("Оберіть файл документа.")).toBeInTheDocument();
        await waitFor(() => expect(screen.getByRole("textbox", { name: /^Кореспондент/ })).toHaveFocus());
        expect(sent).toHaveLength(0);
    });

    it("registers the file in the journal of the address with a unit of that journal", async () => {
        const sent = mockApi("post", "/api/v1/incoming-documents", { id: "doc-9" });
        const { user } = await fillIn();
        await user.click(screen.getByRole("button", { name: "Зареєструвати" }));

        expect(await screen.findByText("Документ зареєстровано")).toBeInTheDocument();
        expect(await navigatedTo()).toBe("/documents/doc-9");
        const form = sent[0]?.body as FormData;
        expect(form.get("title")).toBe("Letter");
        expect(form.get("journalId")).toBe("j-hr");
        expect(form.get("organizationUnitId")).toBe("u-2");
        expect(form.get("typeId")).toBe("type-1");
        expect(form.get("correspondentName")).toBe("ТОВ «Промінь»");
        expect(form.has("correspondentNumber")).toBe(false);
    });

    it("sends of what the file says only what the person took", async () => {
        mockApi(
            "post",
            "/api/v1/incoming-documents/readings",
            makeCapture({
                values: [
                    makeCapturedValue(),
                    makeCapturedValue({ field: "Date", value: "2025-12-03", display: "03.12.2025", snippet: "" }),
                ],
            }),
        );
        mockApi("post", "/api/v1/incoming-documents/duplicate-checks", { duplicate: null });
        const sent = mockApi("post", "/api/v1/incoming-documents", { id: "doc-9" });
        const { user } = await fillIn();

        await user.click(await screen.findByRole("button", { name: "Взяти: Номер кореспондента, 158/01-12" }));
        expect(screen.getByRole("textbox", { name: "Номер кореспондента" })).toHaveValue("158/01-12");
        expect(screen.getByRole("button", { name: "Взяти: Дата кореспондента, 03.12.2025" })).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Зареєструвати" }));

        expect(await screen.findByText("Документ зареєстровано")).toBeInTheDocument();
        const form = sent[0]?.body as FormData;
        expect(form.get("correspondentNumber")).toBe("158/01-12");
        expect(form.has("correspondentDate")).toBe(false);
    });

    it("recognizes a scan only when asked and lets the form be filled by hand when the reading fails", async () => {
        const asked = mockApi("post", "/api/v1/incoming-documents/readings", makeCapture({ state: "NeedsRecognition" }));
        const { user } = await fillIn();

        const recognize = await screen.findByRole("button", { name: "Розпізнати скан" });
        expect(asked).toHaveLength(1);
        mockApi("post", "/api/v1/incoming-documents/readings", () => problem(503, "capture_busy", "Зайнято."));
        await user.click(recognize);

        expect(await screen.findByText(/Зараз не вдалося прочитати дані з файлу/)).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Зареєструвати" })).toBeEnabled();
    });

    it("warns of the earlier registration of the same document and stays when it is refused", async () => {
        const checks = mockApi("post", "/api/v1/incoming-documents/duplicate-checks", {
            duplicate: { index: "ВХ-2026/000001", registeredOn: "2026-11-05", documentId: null },
        });
        mockApi("post", "/api/v1/incoming-documents", () => problem(409, "registration_duplicate", "Цей документ уже зареєстровано."));
        const { user } = await fillIn();
        await user.type(screen.getByRole("textbox", { name: "Номер кореспондента" }), "55");
        await user.type(screen.getByRole("textbox", { name: "Дата кореспондента" }), "03.11.2025");
        // A typed date counts once the field is left.
        await user.tab();

        expect(await screen.findByText("Такий документ уже зареєстровано", undefined, { timeout: 3000 })).toBeInTheDocument();
        expect(screen.getByText(/має індекс ВХ-2026\/000001 від 05\.11\.2026/)).toBeInTheDocument();
        expect(checks.at(-1)?.body).toMatchObject({ correspondentNumber: "55", correspondentDate: "2025-11-03" });

        await user.click(screen.getByRole("button", { name: "Зареєструвати" }));
        expect(await screen.findByText("Цей документ уже зареєстровано.")).toBeInTheDocument();
        expect(screen.getByRole("textbox", { name: "Номер кореспондента" })).toHaveValue("55");
    });
});

describe("RegistrationJournalsPage", () => {
    it("pages the journals here and asks the server for the order and the page of the documents that wait", async () => {
        mockApi(
            "get",
            "/api/v1/registration-journals",
            Array.from({ length: 12 }, (_, index) => makeJournal({ id: `j-${index}`, name: `Журнал ${index}`, entryCount: index })),
        );
        const waiting: Schemas["AwaitingRegistrationDto"] = {
            id: "doc-1",
            title: "Кошторис",
            typeName: "Наказ",
            unitName: "Відділ кадрів",
            flow: "Internal",
            completedAt: "2026-11-05T10:00:00Z",
        };
        const calls = mockApi("get", "/api/v1/registration-journals/awaiting", ({ query }) =>
            Response.json(makePage([waiting], { page: Number(query.get("Page")), pageSize: 10, totalCount: 11 })),
        );
        const { user } = renderPage(<RegistrationJournalsPage />, { path: "/documents/journals" });

        const journals = await screen.findByRole("table", { name: "Журнали реєстрації" });
        expect(within(journals).getAllByRole("row")).toHaveLength(11);
        await user.click(within(journals).getByRole("button", { name: "Записів" }));
        await user.click(within(journals).getByRole("button", { name: "Записів" }));
        expect(within(journals).getAllByRole("row")[1]).toHaveTextContent("Журнал 11");

        const documents = await screen.findByRole("table", { name: "Очікують на реєстрацію" });
        expect(calls[0]?.query.get("PageSize")).toBe("10");
        expect(calls[0]?.query.has("SortBy")).toBe(false);
        await user.click(within(documents).getByRole("button", { name: "Підрозділ" }));
        await waitFor(() => expect(calls.at(-1)?.query.get("SortBy")).toBe("unit"));
        expect(calls.at(-1)?.query.get("Descending")).toBe("false");
        // The order of one table leaves the other alone.
        expect(within(journals).getByRole("columnheader", { name: /^Записів/ })).toHaveAttribute("aria-sort", "descending");
    });

    it("opens a journal and a document that waits by a press anywhere in their rows", async () => {
        mockApi("get", "/api/v1/registration-journals", [makeJournal({ entryCount: 417 })]);
        const waiting: Schemas["AwaitingRegistrationDto"] = {
            id: "doc-1",
            title: "Кошторис",
            typeName: "Наказ",
            unitName: "Відділ кадрів",
            flow: "Internal",
            completedAt: "2026-11-05T10:00:00Z",
        };
        mockApi("get", "/api/v1/registration-journals/awaiting", makePage([waiting], { pageSize: 10 }));
        const first = renderPage(<RegistrationJournalsPage />, { path: "/documents/journals" });
        await first.user.click(await screen.findByText("417"));
        expect(await navigatedTo()).toBe("/documents/journals/j-in");
        first.unmount();

        const second = renderPage(<RegistrationJournalsPage />, { path: "/documents/journals" });
        await second.user.click(await screen.findByText("Відділ кадрів"));
        expect(await navigatedTo()).toBe("/documents/doc-1");
    });
});

describe("JournalsAdminPage", () => {
    it("shows ten journals a page and sorts them by a column", async () => {
        mockApi(
            "get",
            "/api/v1/registration-journals",
            Array.from({ length: 12 }, (_, index) => makeJournal({ id: `j-${index}`, name: `Журнал ${index}` })),
        );
        const { user } = renderPage(<JournalsAdminPage />, { path: "/admin/registration-journals" });

        const table = await screen.findByRole("table");
        expect(within(table).getAllByRole("row")).toHaveLength(11);
        await user.click(screen.getByRole("link", { name: "2" }));
        await waitFor(() => expect(within(screen.getByRole("table")).getAllByRole("row")).toHaveLength(3));

        await user.click(screen.getByRole("button", { name: "Журнал" }));
        await user.click(screen.getByRole("button", { name: "Журнал" }));
        expect(screen.getByRole("columnheader", { name: /^Журнал/ })).toHaveAttribute("aria-sort", "descending");
        const rows = within(screen.getByRole("table")).getAllByRole("row");
        expect(rows).toHaveLength(11);
        expect(rows[1]).toHaveTextContent("Журнал 11");
    });

    it("opens a journal by a press anywhere in its row", async () => {
        mockApi("get", "/api/v1/registration-journals", [makeJournal({ entryCount: 417 })]);
        const { user } = renderPage(<JournalsAdminPage />, { path: "/admin/registration-journals" });

        await user.click(await screen.findByText("417"));
        expect(await navigatedTo()).toBe("/admin/registration-journals/j-in");
    });
});

describe("JournalEditorPage", () => {
    it("keeps the flow of an existing journal and saves its template", async () => {
        const saved = mockApi("put", "/api/v1/registration-journals/{id}", 204);
        mockApi("get", "/api/v1/registration-journals", [makeJournal({ id: "j-1", code: "HR", name: "Кадри", isBuiltIn: false })]);
        mockApi("get", "/api/v1/registration-journals/units", []);
        const { user } = renderPage(<JournalEditorPage />, {
            path: "/admin/registration-journals/:id",
            url: "/admin/registration-journals/j-1",
            user: makeUser({ permissions: [Permissions.documentsJournals] }),
        });

        const template = await screen.findByRole("textbox", { name: "Шаблон індексу" });
        await user.clear(template);
        await user.type(template, "К-{{yyyy}/{{n}");
        await user.click(screen.getByRole("button", { name: "Зберегти" }));

        await waitFor(() => expect(saved).toHaveLength(1));
        expect(saved[0]?.body).toMatchObject({ name: "Кадри", indexTemplate: "К-{yyyy}/{n}", isActive: true, unitIds: [] });
    });

    /**
     * Opens the editor of a journal, or of a new one.
     * @param journal The journal, or none.
     * @returns The page.
     */
    function open(journal?: Schemas["RegistrationJournalDto"]) {
        mockApi("get", "/api/v1/registration-journals", journal ? [journal] : []);
        mockApi("get", "/api/v1/registration-journals/units", [
            { id: "unit-1", name: "Канцелярія", code: "A-01", isOrganization: false, depth: 0 },
            { id: "unit-2", name: "Кадри", code: "A-02", isOrganization: false, depth: 0 },
        ]);
        return renderPage(<JournalEditorPage />, {
            path: journal ? "/admin/registration-journals/:id" : "/admin/registration-journals/new",
            url: `/admin/registration-journals/${journal?.id ?? "new"}`,
            user: makeUser({ permissions: [Permissions.documentsJournals] }),
        });
    }

    it("creates a journal with its flow, its place in the lists and its units", async () => {
        const created = mockApi("post", "/api/v1/registration-journals", { id: "j-9" });
        const { user } = open();
        await user.click(await screen.findByRole("button", { name: "Зберегти" }));
        expect(await screen.findByText("Вкажіть назву.")).toBeInTheDocument();
        expect(screen.getByText("Вкажіть код.")).toBeInTheDocument();

        await user.type(screen.getByRole("textbox", { name: /^Назва/ }), "Накази");
        await user.type(screen.getByRole("textbox", { name: /^Код/ }), "ord");
        await chooseOption(user, "Які документи реєструє", "Внутрішні");
        const order = screen.getByRole("spinbutton", { name: "Порядок у списках" });
        await user.clear(order);
        await user.type(order, "15");
        await user.click(await screen.findByRole("checkbox", { name: "Канцелярія" }));
        await user.click(screen.getByRole("checkbox", { name: "Кадри" }));
        await user.click(screen.getByRole("checkbox", { name: "Канцелярія" }));
        await user.click(screen.getByRole("button", { name: "Зберегти" }));

        await waitFor(() => expect(created).toHaveLength(1));
        expect(created[0]?.body).toMatchObject({ name: "Накази", code: "ord", flow: "Internal", sortOrder: 15, unitIds: ["unit-2"] });
        expect(await navigatedTo()).toBe("/admin/registration-journals");
    });

    it("shows at the template that another journal numbers the same, and any other refusal as a message", async () => {
        const taken = "Такий шаблон має інший журнал.";
        mockApi("put", "/api/v1/registration-journals/{id}", problem(409, "registration_journal_template_taken", taken));
        const { user } = open(makeJournal({ id: "j-1", code: "HR", name: "Кадри", isBuiltIn: false }));
        await user.type(await screen.findByRole("textbox", { name: "Шаблон індексу" }), "-К");
        await user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText(taken)).toBeInTheDocument();
        await waitFor(() => expect(screen.getByRole("textbox", { name: "Шаблон індексу" })).toHaveFocus());

        const refused = mockApi("put", "/api/v1/registration-journals/{id}", () => problem(403, "forbidden", "Немає права."));
        await user.click(screen.getByRole("button", { name: "Зберегти" }));
        await waitFor(() => expect(refused).toHaveLength(1));
        expect(await screen.findByText("Немає права.")).toBeInTheDocument();
    });

    it("deletes a journal without entries after a question and keeps one the server does not let go", async () => {
        const removed = mockApi(
            "delete",
            "/api/v1/registration-journals/{id}",
            problem(409, "registration_journal_in_use", "Журнал уже має записи."),
        );
        const { user } = open(makeJournal({ id: "j-1", code: "HR", name: "Кадри", isBuiltIn: false, canDelete: true }));
        await user.click(await screen.findByRole("button", { name: "Видалити журнал" }));
        await answerQuestion(user, "Видалити");
        expect(await screen.findByText("Журнал уже має записи.")).toBeInTheDocument();
        expect(removed).toHaveLength(1);

        mockApi("delete", "/api/v1/registration-journals/{id}", 204);
        await user.click(screen.getByRole("button", { name: "Видалити журнал" }));
        await answerQuestion(user, "Видалити");
        expect(await screen.findByText("Журнал видалено")).toBeInTheDocument();
        expect(await navigatedTo()).toBe("/admin/registration-journals");
    });

    it("offers no deletion of a built-in journal and says so of one that has entries", async () => {
        const page = open(makeJournal({ id: "j-1", isBuiltIn: true, canDelete: false }));
        expect(await screen.findByText(/^Вбудований журнал не видаляють/)).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Видалити журнал" })).not.toBeInTheDocument();
        page.unmount();

        open(makeJournal({ id: "j-2", isBuiltIn: false, canDelete: false }));
        expect(await screen.findByText(/^Журнал має записи/)).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Видалити журнал" })).toBeDisabled();
    });

    it("says that a journal is gone", async () => {
        mockApi("get", "/api/v1/registration-journals", []);
        renderPage(<JournalEditorPage />, {
            path: "/admin/registration-journals/:id",
            url: "/admin/registration-journals/j-5",
            user: makeUser({ permissions: [Permissions.documentsJournals] }),
        });

        expect(await screen.findByText("Журнал не знайдено")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До журналів" })).toHaveAttribute("href", "/admin/registration-journals");
    });
});
