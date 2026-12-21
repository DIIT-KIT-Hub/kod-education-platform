import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makeProfile, type Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { chooseFormat, chooseOption, expectFormat, formatChoice, formatsOffered, optionsOf } from "@/test/signing";
import { DocumentEditorPage } from "./DocumentEditorPage";

/** A unit the author registers documents in. */
const unit: Schemas["UnitOptionDto"] = { id: "unit-1", name: "Відділ кадрів", code: "HR", isOrganization: false, depth: 1 };

/** Another unit of the author. */
const otherUnit: Schemas["UnitOptionDto"] = { id: "unit-2", name: "Бухгалтерія", code: "ACC", isOrganization: false, depth: 1 };

/**
 * A person found for the signing route.
 * @param id The identifier.
 * @param fullName The name.
 * @returns The person.
 */
function person(id: string, fullName: string): Schemas["UserLookupItemDto"] {
    return { id, fullName, email: `${id}@example.com`, position: "Директор", photoId: null };
}

/** A rejected document with two signers, one of whom signed the current file. */
const rejected: Schemas["DocumentEditModelDto"] = {
    id: "doc-1",
    registrationNumber: "2026-0007",
    title: "Наказ про відпустки",
    description: "Графік на рік",
    kind: "Order",
    status: "Rejected",
    unit,
    signingMode: "Sequential",
    signature: { format: "PAdES", packaging: "Enveloped", level: "B-LT" },
    signers: [person("u-1", "Ірина Коваль"), person("u-2", "Петро Шевчук")],
    file: { fileName: "nakaz.pdf", contentType: "application/pdf", size: 2048, sha256: "aa", isPdf: true },
    signedBy: ["u-1"],
};

/** The levels of CAdES, highest first. */
const cadesLevels = [
    "CAdES-X Long — довгостроковий, з повними даними ЦСК для перевірки",
    "CAdES-X Long — довгостроковий, з повними даними для перевірки",
    "CAdES-C — додається посилання на повні дані для перевірки",
    "CAdES-T — додається позначка часу",
    "CAdES-BES — базова перевірка достовірності й цілісності даних",
];

/** The levels of XAdES, highest first. */
const xadesLevels = [
    "XAdES-B-LTA — підпис для тривалого (архівного) зберігання",
    "XAdES-B-LT — додаються повні дані для перевірки",
    "XAdES-B-T — додається позначка часу",
    "XAdES-B-B — базова перевірка достовірності й цілісності даних",
];

/**
 * Renders the editor of a new document.
 * @param units The units of the author.
 * @returns The page.
 */
function renderNew(units: Schemas["UnitOptionDto"][] = [unit]) {
    mockApi("get", "/api/v1/documents/author-units", units);
    mockApi("get", "/api/v1/profile", makeProfile());
    return renderPage(<DocumentEditorPage />, { path: "/documents/new", url: "/documents/new" });
}

/**
 * Renders the editor of an existing document.
 * @param answer The answer of the edit model.
 * @returns The page.
 */
function renderExisting(answer: Schemas["DocumentEditModelDto"] | Response) {
    mockApi("get", "/api/v1/documents/author-units", [unit]);
    mockApi("get", "/api/v1/profile", makeProfile());
    mockApi("get", "/api/v1/documents/{id}/edit", () => (answer instanceof Response ? answer : Response.json(answer)));
    return renderPage(<DocumentEditorPage />, { path: "/documents/:id/edit", url: "/documents/doc-1/edit" });
}

/**
 * The hidden file input of the drop zone.
 * @returns The input.
 */
function fileInput(): HTMLInputElement {
    return document.querySelector('input[type="file"]') as HTMLInputElement;
}

/**
 * Finds a person through the search field and adds them to the route.
 * @param page The rendered page.
 * @param name The name shown in the results.
 */
async function addSigner(page: ReturnType<typeof renderPage>, name: string): Promise<void> {
    await page.user.type(screen.getByRole("searchbox", { name: "Прізвище, ім'я або електронна пошта" }), "Ір");
    await page.user.click(await screen.findByRole("button", { name: new RegExp(name) }));
}

/**
 * Unfolds the settings of the signature (a folded panel hides its fields).
 * @param page The rendered page.
 */
async function openSignature(page: ReturnType<typeof renderPage>): Promise<void> {
    const title = await screen.findByText("Формат підпису для всіх підписантів");
    expect(title.closest("details")).not.toHaveAttribute("open");
    await page.user.click(title);
    expect(title.closest("details")).toHaveAttribute("open");
}

describe("DocumentEditorPage", () => {
    it("says when the search of signers finds nobody or only people already on the route", async () => {
        mockApi("get", "/api/v1/documents/signers", (request) =>
            Response.json(request.query.get("term") === "ии" ? [] : [person("u-1", "Ірина Коваль")]),
        );
        const page = renderNew();
        const search = await screen.findByRole("searchbox", { name: "Прізвище, ім'я або електронна пошта" });

        await page.user.type(search, "ии");
        expect(await screen.findByRole("status")).toHaveTextContent("Нікого не знайдено");

        await page.user.clear(search);
        await addSigner(page, "Ірина Коваль");
        await page.user.type(search, "Ір");
        expect(await screen.findByText("Усіх знайдених уже додано до маршруту")).toBeInTheDocument();
    });

    it("creates a document with its file and route and sends it to signing", async () => {
        const created = mockApi("post", "/api/v1/documents", { id: "doc-9" });
        const searched = mockApi("get", "/api/v1/documents/signers", [person("u-1", "Ірина Коваль")]);
        const page = renderNew();

        expect(await screen.findByRole("heading", { name: "Новий документ" })).toBeInTheDocument();
        expect(
            screen.getByText("Щоб надіслати документ, додайте хоча б одного підписанта. Чернетку можна зберегти й без нього."),
        ).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Створити й надіслати на підпис" })).toBeDisabled();

        await page.user.upload(fileInput(), new File(["%PDF"], "Grafik.pdf", { type: "application/pdf" }));
        expect(screen.getByRole("textbox", { name: /Назва/ })).toHaveValue("Grafik");
        await addSigner(page, "Ірина Коваль");
        expect(searched[0]?.query.get("term")).toBe("Ір");
        // One signer has no order to choose.
        expect(screen.queryByRole("radio", { name: /Паралельно/ })).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Перемістити вище" })).not.toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Створити й надіслати на підпис" }));

        expect(await screen.findByText("Документ створено й надіслано на підпис")).toBeInTheDocument();
        expect(await navigatedTo()).toBe("/documents/doc-9");
        const form = created[0]?.body as FormData;
        expect(form.get("title")).toBe("Grafik");
        expect(form.get("kind")).toBe("Memo");
        expect(form.get("organizationUnitId")).toBe("unit-1");
        expect(form.get("signingMode")).toBe("Sequential");
        expect(form.getAll("signerIds")).toEqual(["u-1"]);
        expect(form.get("submit")).toBe("true");
        expect((form.get("file") as File).name).toBe("Grafik.pdf");
        // A PDF is signed as a PDF unless the author chooses otherwise.
        expect(form.get("signatureFormat")).toBe("PAdES");
        expect(form.get("signaturePackaging")).toBe("Enveloped");
        expect(form.get("signatureLevel")).toBe("B-LT");
        expect(created[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
    });

    it("offers a route only the formats that gather every signature in one file and sends the author's choice", async () => {
        const created = mockApi("post", "/api/v1/documents", { id: "doc-9" });
        const page = renderNew();
        await screen.findByRole("heading", { name: "Новий документ" });
        await page.user.upload(fileInput(), new File(["PK"], "Grafik.docx"));
        await openSignature(page);

        // Without XAdES and ASiC-S (the library appends nothing to them) and PAdES (not a PDF); a document that is no PDF
        // is signed as CAdES.
        expect(await formatsOffered(page.user)).toEqual(["CAdES", "ASiC-E"]);
        expectFormat("CAdES");
        expect(await optionsOf(page.user, formatChoice)).toContain("ASiC-E. Дані та підпис зберігаються в архіві (розширений формат)");
        expect(screen.queryByText(/Рекомендуємо підписувати документи у форматі ASiC-E/)).not.toBeInTheDocument();
        expect(await optionsOf(page.user, "Тип підпису")).toEqual([
            "Підпис та дані в окремих файлах (detached)",
            "Підпис та дані в одному файлі (enveloped)",
        ]);
        expect(await optionsOf(page.user, "Формат підпису")).toEqual(cadesLevels);
        expect(screen.getByRole("combobox", { name: "Формат підпису" })).toHaveTextContent(cadesLevels[0] ?? "");
        // The algorithm is every signer's own choice when signing, never the route's.
        expect(screen.queryByRole("combobox", { name: "Алгоритм підпису" })).not.toBeInTheDocument();

        // ASiC: the type is the signature inside the container, and it decides the levels.
        await chooseFormat(page.user, "ASiC-E");
        expect(await optionsOf(page.user, "Тип підпису")).toEqual(["CAdES", "XAdES"]);
        expect(screen.getByRole("combobox", { name: "Тип підпису" })).toHaveTextContent("XAdES");
        expect(await optionsOf(page.user, "Формат підпису")).toEqual(xadesLevels);
        expect(screen.getByRole("combobox", { name: "Формат підпису" })).toHaveTextContent(xadesLevels[1] ?? "");
        await chooseOption(page.user, "Тип підпису", "CAdES");
        expect(await optionsOf(page.user, "Формат підпису")).toEqual(cadesLevels);
        expect(screen.getByRole("combobox", { name: "Формат підпису" })).toHaveTextContent(cadesLevels[0] ?? "");

        await chooseFormat(page.user, "CAdES");
        await chooseOption(page.user, "Тип підпису", "Підпис та дані в окремих файлах (detached)");
        await chooseOption(page.user, "Формат підпису", cadesLevels[3] ?? "");
        await page.user.click(screen.getByRole("button", { name: "Зберегти чернетку" }));

        expect(await screen.findByText("Чернетку збережено")).toBeInTheDocument();
        const form = created[0]?.body as FormData;
        expect(form.get("signatureFormat")).toBe("CAdES");
        expect(form.get("signaturePackaging")).toBe("Detached");
        expect(form.get("signatureLevel")).toBe("T");
    });

    it("sends the level of the signature inside an ASiC container", async () => {
        const created = mockApi("post", "/api/v1/documents", { id: "doc-9" });
        const page = renderNew();
        await screen.findByRole("heading", { name: "Новий документ" });
        await page.user.upload(fileInput(), new File(["PK"], "Grafik.docx"));
        await openSignature(page);

        await chooseFormat(page.user, "ASiC-E");
        // ASiC-E holds XAdES unless the author chooses CAdES.
        expect(screen.getByRole("combobox", { name: "Тип підпису" })).toHaveTextContent("XAdES");
        await chooseOption(page.user, "Тип підпису", "CAdES");
        await chooseOption(page.user, "Формат підпису", cadesLevels[2] ?? "");
        await page.user.click(screen.getByRole("button", { name: "Зберегти чернетку" }));

        expect(await screen.findByText("Чернетку збережено")).toBeInTheDocument();
        const form = created[0]?.body as FormData;
        expect(form.get("signatureFormat")).toBe("AsicE");
        expect(form.get("signaturePackaging")).toBe("Enveloped");
        expect(form.get("signatureLevel")).toBe("C");
    });

    it("warns that another format annuls the signatures already made", async () => {
        const updated = mockApi("put", "/api/v1/documents/{id}", 204);
        const page = renderExisting(rejected);
        await screen.findByRole("heading", { name: "Редагування документа" });
        expect(screen.queryByText("Підписи буде анульовано")).not.toBeInTheDocument();
        await openSignature(page);

        // Another level of the same kind continues the signatures.
        await chooseOption(page.user, "Формат підпису", /^PAdES-B-LTA/);
        expect(screen.queryByText("Підписи буде анульовано")).not.toBeInTheDocument();

        await chooseFormat(page.user, "ASiC-E");
        expect(screen.getByText("Підписи буде анульовано")).toBeInTheDocument();
        expect(screen.queryByText("Підпис збережеться")).not.toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));

        expect(await screen.findByText("Зміни збережено")).toBeInTheDocument();
        expect((updated[0]?.body as FormData).get("signatureFormat")).toBe("AsicE");
    });

    it("keeps an ASiC-S route an earlier version set and says its signatures stay apart", async () => {
        const updated = mockApi("put", "/api/v1/documents/{id}", 204);
        const page = renderExisting({ ...rejected, signature: { format: "AsicS", packaging: "Enveloped", level: "XL-CSK" } });
        await screen.findByRole("heading", { name: "Редагування документа" });
        await openSignature(page);

        expect(await formatsOffered(page.user)).toEqual(["PAdES", "CAdES", "ASiC-E", "ASiC-S"]);
        expectFormat("ASiC-S");
        expect(
            screen.getByText(
                "Контейнер ASiC-S: кожен підписант створює власний архів із документом і своїм підписом, підписи не збираються в одному файлі.",
            ),
        ).toBeInTheDocument();
        expect(screen.queryByText("Підписи буде анульовано")).not.toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));

        expect(await screen.findByText("Зміни збережено")).toBeInTheDocument();
        const form = updated[0]?.body as FormData;
        expect(form.get("signatureFormat")).toBe("AsicS");
        expect(form.get("signatureLevel")).toBe("XL-CSK");
    });

    it("offers a kept XAdES route enveloped as Дія does and refuses it for a document that is no XML", async () => {
        const updated = mockApi("put", "/api/v1/documents/{id}", 204);
        const page = renderExisting({
            ...rejected,
            signature: { format: "XAdES", packaging: "Detached", level: "B-LT" },
            file: { fileName: "nakaz.docx", contentType: "application/octet-stream", size: 2048, sha256: "aa", isPdf: false },
        });
        await screen.findByRole("heading", { name: "Редагування документа" });
        await openSignature(page);
        expectFormat("XAdES");
        expect(await optionsOf(page.user, "Тип підпису")).toEqual([
            "Підпис та дані в окремих файлах (detached)",
            "Підпис та дані в одному файлі (enveloped)",
        ]);

        // Enveloped puts the signature inside an XML document: a .docx cannot take it, and the route is not saved.
        await chooseOption(page.user, "Тип підпису", "Підпис та дані в одному файлі (enveloped)");
        expect(screen.getByText(/вкладає підпис у сам документ XML: оберіть файл XML/)).toBeInTheDocument();
        expect(screen.getByRole("combobox", { name: "Тип підпису" })).toHaveAttribute("aria-invalid", "true");
        expect(screen.getByRole("button", { name: "Зберегти зміни" })).toBeDisabled();
        expect(screen.getByRole("button", { name: "Зберегти й надіслати на підпис" })).toBeDisabled();

        // An XML document takes it.
        await page.user.upload(fileInput(), new File(["<order/>"], "nakaz.xml", { type: "application/xml" }));
        expect(screen.queryByText(/оберіть файл XML/)).not.toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));

        expect(await screen.findByText("Зміни збережено")).toBeInTheDocument();
        const form = updated[0]?.body as FormData;
        expect(form.get("signatureFormat")).toBe("XAdES");
        expect(form.get("signaturePackaging")).toBe("Enveloped");
    });

    it("warns that another signature inside an ASiC container annuls the signatures, another level does not", async () => {
        const page = renderExisting({ ...rejected, signature: { format: "AsicE", packaging: "Enveloped", level: "B-LT" } });
        await screen.findByRole("heading", { name: "Редагування документа" });
        await openSignature(page);
        expectFormat("ASiC-E");
        expect(screen.getByRole("combobox", { name: "Тип підпису" })).toHaveTextContent("XAdES");

        await chooseOption(page.user, "Формат підпису", xadesLevels[0] ?? "");
        expect(screen.queryByText("Підписи буде анульовано")).not.toBeInTheDocument();

        await chooseOption(page.user, "Тип підпису", "CAdES");
        expect(screen.getByText("Підписи буде анульовано")).toBeInTheDocument();

        await chooseOption(page.user, "Тип підпису", "XAdES");
        expect(screen.queryByText("Підписи буде анульовано")).not.toBeInTheDocument();
    });

    it("asks for a file, a title and a unit and refuses files it cannot register", async () => {
        const created = mockApi("post", "/api/v1/documents", { id: "doc-9" });
        const page = renderNew([unit, otherUnit]);
        await screen.findByRole("heading", { name: "Новий документ" });

        await page.user.click(screen.getByRole("button", { name: "Зберегти чернетку" }));
        expect(await screen.findByText("Вкажіть назву документа.")).toBeInTheDocument();
        expect(screen.getByText("Оберіть підрозділ.")).toBeInTheDocument();

        await page.user.type(screen.getByRole("textbox", { name: /Назва/ }), "Службова записка");
        const combobox = screen.getByRole("combobox", { name: /Підрозділ/ });
        await page.user.click(combobox);
        await page.user.click(
            within(document.getElementById(combobox.getAttribute("aria-controls") ?? "") as HTMLElement).getByRole("option", {
                name: "Бухгалтерія",
            }),
        );
        await page.user.click(screen.getByRole("button", { name: "Зберегти чернетку" }));
        expect(await screen.findByText("Оберіть файл документа.")).toBeInTheDocument();

        fireEvent.change(fileInput(), { target: { files: [new File(["MZ"], "setup.exe")] } });
        expect(await screen.findByText("Цей тип файлу не підтримується.")).toBeInTheDocument();
        const large = new File(["x"], "big.pdf");
        Object.defineProperty(large, "size", { value: 26 * 1024 * 1024 });
        fireEvent.change(fileInput(), { target: { files: [large] } });
        expect(await screen.findByText("Файл більший за 25 МБ. Оберіть менший.")).toBeInTheDocument();
        expect(created).toHaveLength(0);
    });

    it("saves a draft without signers and shows why the server refused one", async () => {
        let attempt = 0;
        const created = mockApi("post", "/api/v1/documents", () =>
            ++attempt === 1 ? problem(400, "validation", "Назва вже зайнята.") : Response.json({ id: "doc-3" }),
        );
        const page = renderNew();
        await screen.findByRole("heading", { name: "Новий документ" });
        await page.user.upload(fileInput(), new File(["text"], "notes.txt", { type: "text/plain" }));

        await page.user.click(screen.getByRole("button", { name: "Зберегти чернетку" }));
        expect(await screen.findByText("Назва вже зайнята.")).toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Зберегти чернетку" }));

        expect(await screen.findByText("Чернетку збережено")).toBeInTheDocument();
        expect(await navigatedTo()).toBe("/documents/doc-3");
        expect((created[1]?.body as FormData).get("submit")).toBe("false");
    });

    it("changes a rejected document: kept signatures, a new order and the signatures a change annuls", async () => {
        const updated = mockApi("put", "/api/v1/documents/{id}", 204);
        const page = renderExisting(rejected);

        expect(await screen.findByRole("heading", { name: "Редагування документа" })).toBeInTheDocument();
        expect(screen.getByText("Документ відхилено")).toBeInTheDocument();
        expect(screen.getByText("Поточний файл · 2 КБ")).toBeInTheDocument();
        expect(screen.getByRole("textbox", { name: /Назва/ })).toHaveValue("Наказ про відпустки");
        expect(screen.getAllByText("Підпис збережеться")).toHaveLength(1);

        // The signer who signed moves down; then is taken off the route, so their signature goes.
        await page.user.click(screen.getAllByRole("button", { name: "Перемістити нижче" })[0] as HTMLElement);
        const route = (screen.getAllByRole("button", { name: "Перемістити вище" })[0] as HTMLElement).closest("ol") as HTMLElement;
        expect(within(route).getAllByRole("listitem")[0]).toHaveTextContent("Петро Шевчук");
        await page.user.click(screen.getAllByRole("button", { name: "Прибрати" })[1] as HTMLElement);
        expect(screen.getByText("Частину підписів буде анульовано")).toBeInTheDocument();
        expect(screen.getByText(/Підписи тих, кого Ви прибрали з маршруту \(1\)/)).toBeInTheDocument();

        await page.user.click(screen.getByRole("button", { name: "Зберегти й надіслати на підпис" }));
        expect(await screen.findByText("Зміни збережено, документ надіслано на підпис")).toBeInTheDocument();
        expect(await navigatedTo()).toBe("/documents/doc-1");
        const form = updated[0]?.body as FormData;
        expect(form.getAll("signerIds")).toEqual(["u-2"]);
        expect(form.get("kind")).toBe("Order");
        expect(form.get("file")).toBeNull();
    });

    it("asks for the order only once there are two signers and numbers only a route signed in turn", async () => {
        const updated = mockApi("put", "/api/v1/documents/{id}", 204);
        const page = renderExisting(rejected);
        await screen.findByRole("heading", { name: "Редагування документа" });
        expect(screen.getAllByRole("button", { name: "Перемістити вище" })).toHaveLength(2);

        await page.user.click(screen.getByRole("radio", { name: /Паралельно/ }));
        expect(screen.queryByRole("button", { name: "Перемістити вище" })).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Перемістити нижче" })).not.toBeInTheDocument();
        expect(screen.getAllByRole("button", { name: "Прибрати" })).toHaveLength(2);

        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));
        expect(await screen.findByText("Зміни збережено")).toBeInTheDocument();
        expect((updated[0]?.body as FormData).get("signingMode")).toBe("Parallel");
    });

    it("unfolds the settings of the signature when the chosen type does not suit a new file", async () => {
        const page = renderExisting({
            ...rejected,
            signature: { format: "XAdES", packaging: "Enveloped", level: "B-LT" },
            signedBy: [],
            file: { fileName: "nakaz.xml", contentType: "application/xml", size: 2048, sha256: "aa", isPdf: false },
        });
        const panel = (await screen.findByText("Формат підпису для всіх підписантів")).closest("details");
        expect(panel).not.toHaveAttribute("open");

        await page.user.upload(fileInput(), new File(["PK"], "nakaz.docx"));

        await waitFor(() => expect(panel).toHaveAttribute("open"));
        expect(screen.getByRole("button", { name: "Зберегти зміни" })).toBeDisabled();
    });

    it("asks before unsaved changes are left behind", async () => {
        const page = renderExisting(rejected);
        await screen.findByRole("heading", { name: "Редагування документа" });
        await page.user.type(screen.getByRole("textbox", { name: /Назва/ }), " 2027");

        await page.user.click(screen.getByRole("link", { name: "Скасувати" }));
        const question = (await screen.findByRole("heading", { name: "Вийти без збереження?" })).closest("dialog") as HTMLElement;
        expect(screen.queryByTestId("location")).not.toBeInTheDocument();
        await page.user.click(within(question).getByRole("button", { name: "Скасувати" }));
        await waitFor(() => expect(screen.queryByRole("heading", { name: "Вийти без збереження?" })).not.toBeInTheDocument());
        expect(screen.getByRole("textbox", { name: /Назва/ })).toHaveValue("Наказ про відпустки 2027");

        await page.user.click(screen.getByRole("link", { name: "Скасувати" }));
        const again = (await screen.findByRole("heading", { name: "Вийти без збереження?" })).closest("dialog") as HTMLElement;
        await page.user.click(within(again).getByRole("button", { name: "Вийти без збереження" }));
        expect(await navigatedTo()).toBe("/documents/doc-1");
    });

    it("leaves an unchanged or a saved document without a question", async () => {
        mockApi("put", "/api/v1/documents/{id}", 204);
        const unchanged = renderExisting(rejected);
        await unchanged.user.click(await screen.findByRole("link", { name: "Скасувати" }));
        expect(await navigatedTo()).toBe("/documents/doc-1");
        unchanged.unmount();

        const saved = renderExisting(rejected);
        await screen.findByRole("heading", { name: "Редагування документа" });
        await saved.user.click(screen.getAllByRole("button", { name: "Прибрати" })[1] as HTMLElement);
        await saved.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));
        expect(await navigatedTo()).toBe("/documents/doc-1");
        expect(screen.queryByRole("heading", { name: "Вийти без збереження?" })).not.toBeInTheDocument();
    });

    it("warns that a new file annuls every signature and keeps none", async () => {
        const updated = mockApi("put", "/api/v1/documents/{id}", 204);
        const page = renderExisting(rejected);
        await screen.findByRole("heading", { name: "Редагування документа" });

        await page.user.upload(fileInput(), new File(["%PDF-2"], "nakaz-2.pdf", { type: "application/pdf" }));
        expect(screen.getByText("nakaz-2.pdf")).toBeInTheDocument();
        expect(screen.getByText(/Після збереження 1 підпис буде анульовано/)).toBeInTheDocument();
        expect(screen.queryByText("Підпис збережеться")).not.toBeInTheDocument();

        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));
        expect(await screen.findByText("Зміни збережено")).toBeInTheDocument();
        await waitFor(() => expect((updated[0]?.body as FormData).get("submit")).toBe("false"));
        expect(((updated[0]?.body as FormData).get("file") as File).name).toBe("nakaz-2.pdf");
    });

    it("says when a document cannot be changed", async () => {
        renderExisting(problem(404, "not_found", "Документ не знайдено."));

        expect(await screen.findByText("Документ не можна змінити")).toBeInTheDocument();
        expect(screen.getByText("Документ не знайдено.")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До документа" })).toHaveAttribute("href", "/documents/doc-1");
    });
});
