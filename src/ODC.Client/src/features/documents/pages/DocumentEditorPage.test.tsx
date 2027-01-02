import { act, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it } from "vitest";
import {
    answerQuestion,
    inTurn,
    makeCapture,
    makeAnnex,
    makeField,
    makeRoute,
    makeRouteMember,
    makeTypeOption,
    makeTypeOptions,
    routeOf,
    typeIds,
} from "@/features/documents/testing/helpers";
import { makeProfile, makeUser, type Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { chooseFormat, chooseOption, expectFormat, formatChoice, formatsOffered, optionsOf } from "@/test/signing";
import { DocumentEditorPage } from "./DocumentEditorPage";

/** A unit the author registers documents in. */
const unit: Schemas["UnitOptionDto"] = { id: "unit-1", name: "Відділ кадрів", code: "HR", isOrganization: false, depth: 1 };

/** Another unit of the author. */
const otherUnit: Schemas["UnitOptionDto"] = { id: "unit-2", name: "Бухгалтерія", code: "ACC", isOrganization: false, depth: 1 };

/**
 * A person found for the route.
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
    type: { id: typeIds.order, name: "Наказ" },
    fields: [],
    tags: [],
    counterparties: [],
    status: "Rejected",
    unit,
    signature: { format: "PAdES", packaging: "Enveloped", level: "B-LT", international: false },
    stages: inTurn(
        { person: person("u-1", "Ірина Коваль"), role: "Sign" as const, addressee: null, invitee: null },
        { person: person("u-2", "Петро Шевчук"), role: "Sign" as const, addressee: null, invitee: null },
    ),
    file: { fileName: "nakaz.pdf", contentType: "application/pdf", size: 2048, sha256: "aa", isPdf: true, isTextTruncated: false },
    signedBy: ["u-1"],
    templateId: null,
    bodyHtml: null,
    awaitsFile: false,
    revision: 3,
};

/** The levels of CAdES, highest first. */
const cadesLevels = [
    "CAdES-X Long — довгостроковий, з повними даними надавача для перевірки",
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
 * @param routes The saved routes.
 * @param options How the page is opened.
 * @param options.url The address.
 * @param options.permissions The permissions of the author (all by default).
 * @returns The page.
 */
function renderNew(
    units: Schemas["UnitOptionDto"][] = [unit],
    routes: Schemas["SavedRouteDto"][] = [],
    { url = "/documents/new", permissions }: { url?: string; permissions?: string[] } = {},
) {
    mockApi("get", "/api/v1/saved-routes", routes);
    mockApi("get", "/api/v1/documents/author-units", units);
    mockApi("get", "/api/v1/profile", makeProfile());
    return renderPage(<DocumentEditorPage />, {
        path: "/documents/new",
        url,
        ...(permissions ? { user: makeUser({ permissions }) } : {}),
    });
}

/**
 * Renders the editor of an existing document.
 * @param answer The answer of the edit model.
 * @param routes The saved routes.
 * @returns The page.
 */
function renderExisting(answer: Schemas["DocumentEditModelDto"] | Response, routes: Schemas["SavedRouteDto"][] = []) {
    mockApi("get", "/api/v1/saved-routes", routes);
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
    await page.user.type(screen.getByRole("searchbox", { name: "Знайти учасника" }), "Ір");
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

beforeEach(() => {
    mockApi("post", "/api/v1/documents/readings", makeCapture());
    mockApi("get", "/api/v1/document-types", makeTypeOptions());
    mockApi("get", "/api/v1/documents/{id}/annexes", []);
    mockApi("get", "/api/v1/document-templates", []);
});

describe("DocumentEditorPage", () => {
    it("asks for the own fields of the chosen type and sends them with the tags", async () => {
        mockApi("get", "/api/v1/document-types", [
            ...makeTypeOptions(),
            makeTypeOption("type-1", "Рахунок", {
                fields: [makeField({ isRequired: true }), makeField({ key: "sum", label: "Сума", kind: "Number" })],
            }),
        ]);
        mockApi("get", "/api/v1/documents/tags", []);
        const created = mockApi("post", "/api/v1/documents", { id: "doc-9" });
        const page = renderNew();
        await screen.findByRole("heading", { name: "Новий документ" });
        expect(screen.queryByRole("textbox", { name: /Контрагент/ })).not.toBeInTheDocument();

        await chooseOption(page.user, "Вид документа", "Рахунок");
        await page.user.upload(fileInput(), new File(["%PDF"], "Rahunok.pdf", { type: "application/pdf" }));
        await page.user.click(screen.getByRole("button", { name: "Зберегти чернетку" }));

        expect(await screen.findByText("Заповніть це поле.")).toBeInTheDocument();
        await waitFor(() => expect(screen.getByRole("textbox", { name: /Контрагент/ })).toHaveFocus());
        expect(created).toHaveLength(0);

        await page.user.type(screen.getByRole("textbox", { name: /Контрагент/ }), "ТОВ «Приклад»");
        await page.user.type(screen.getByRole("textbox", { name: "Сума" }), "1250,50");
        await page.user.type(screen.getByRole("textbox", { name: "Теги" }), "закупівлі{Enter}");
        await page.user.click(screen.getByRole("button", { name: "Зберегти чернетку" }));

        expect(await screen.findByText("Чернетку збережено")).toBeInTheDocument();
        const form = created[0]?.body as FormData;
        expect(form.get("typeId")).toBe("type-1");
        expect(form.get("fields[0].key")).toBe("partner");
        expect(form.get("fields[0].value")).toBe("ТОВ «Приклад»");
        expect(form.get("fields[1].key")).toBe("sum");
        expect(form.get("fields[1].value")).toBe("1250,50");
        expect(form.getAll("tags")).toEqual(["закупівлі"]);
    });

    it("starts the route of a new document from the default one of its type, until the author composes their own", async () => {
        mockApi("get", "/api/v1/document-types", [
            makeTypeOption(typeIds.memo, "Службова записка"),
            makeTypeOption(typeIds.order, "Наказ", { defaultRouteId: "r-1" }),
            makeTypeOption(typeIds.contract, "Договір", { defaultRouteId: "r-2" }),
        ]);
        const page = renderNew([unit], [orders, committee]);
        await screen.findByRole("heading", { name: "Новий документ" });
        expect(onRoute()).toEqual([]);

        await chooseOption(page.user, "Вид документа", "Наказ");
        expect(await screen.findByText("Додано маршрут за замовчуванням: Кадрові накази")).toBeInTheDocument();
        expect(onRoute()).toHaveLength(3);

        // Untouched, it gives way to nothing for a type without a route.
        await chooseOption(page.user, "Вид документа", "Службова записка");
        expect(onRoute()).toEqual([]);

        await chooseOption(page.user, "Вид документа", "Наказ");
        await page.user.click(screen.getAllByRole("button", { name: "Прибрати" })[0] as HTMLElement);
        expect(onRoute()).toHaveLength(2);
        await chooseOption(page.user, "Вид документа", "Договір");
        expect(onRoute()).toHaveLength(2);
    });

    it("keeps an inactive type, the values and the tags of a document that has them", async () => {
        mockApi("get", "/api/v1/document-types", [
            makeTypeOption(typeIds.order, "Наказ", { isActive: false, fields: [makeField()] }),
            makeTypeOption(typeIds.memo, "Службова записка"),
            makeTypeOption(typeIds.act, "Акт", { isActive: false }),
        ]);
        const page = renderExisting({
            ...rejected,
            fields: [{ key: "partner", label: "Контрагент", kind: "Text", value: "ТОВ «Приклад»" }],
            tags: ["кадри"],
        });
        await screen.findByRole("heading", { name: "Редагування документа" });

        expect(screen.getByRole("textbox", { name: "Контрагент" })).toHaveValue("ТОВ «Приклад»");
        expect(screen.getByRole("button", { name: "Прибрати тег «кадри»" })).toBeInTheDocument();
        expect(await optionsOf(page.user, "Вид документа")).toEqual(["Наказ", "Службова записка"]);
    });

    it("keeps the counterparties of a document and sends them", async () => {
        const saved = mockApi("put", "/api/v1/documents/{id}", 204);
        const page = renderExisting({ ...rejected, counterparties: [{ id: "cp-1", name: "ТОВ «Приклад»" }] });
        expect(await screen.findByRole("button", { name: "Прибрати контрагента: ТОВ «Приклад»" })).toBeInTheDocument();

        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));

        await waitFor(() => expect(saved).toHaveLength(1));
        const sent = [...(saved[0]?.body as FormData).entries()].filter(([key]) => key.startsWith("counterpartyIds"));
        expect(sent.map(([, value]) => value)).toEqual(["cp-1"]);
    });

    it("says when the search of signers finds nobody or only people already on the route", async () => {
        mockApi("get", "/api/v1/documents/signers", (request) =>
            Response.json(request.query.get("term") === "ии" ? [] : [person("u-1", "Ірина Коваль")]),
        );
        const page = renderNew();
        const search = await screen.findByRole("searchbox", { name: "Знайти учасника" });

        await page.user.type(search, "ии");
        expect(await screen.findByText("Нікого не знайдено")).toBeInTheDocument();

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
            screen.getByText(
                "Щоб надіслати документ, додайте хоча б одного учасника, який підписує, погоджує або ознайомлюється. Чернетку можна зберегти й без нього.",
            ),
        ).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Створити й надіслати на підпис" })).toBeDisabled();

        await page.user.upload(fileInput(), new File(["%PDF"], "Grafik.pdf", { type: "application/pdf" }));
        expect(screen.getByRole("textbox", { name: /Назва/ })).toHaveValue("Grafik");
        await addSigner(page, "Ірина Коваль");
        expect(searched[0]?.query.get("term")).toBe("Ір");
        // One person has no order to change.
        expect(screen.queryByRole("button", { name: "На етап раніше" })).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Перемістити етап 1 вище" })).not.toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Створити й надіслати на підпис" }));

        expect(await screen.findByText("Документ створено й надіслано на підпис")).toBeInTheDocument();
        expect(await navigatedTo()).toBe("/documents/doc-9");
        const form = created[0]?.body as FormData;
        expect(form.get("title")).toBe("Grafik");
        expect(form.get("typeId")).toBe(typeIds.memo);
        expect(form.get("organizationUnitId")).toBe("unit-1");
        expect(routeOf(form)).toEqual([["u-1 Sign"]]);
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
        expect(await optionsOf(page.user, "Розміщення підпису")).toEqual([
            "Підпис та дані в окремих файлах (detached)",
            "Підпис та дані в одному файлі (enveloped)",
        ]);
        expect(await optionsOf(page.user, "Рівень підпису")).toEqual(cadesLevels);
        expect(screen.getByRole("combobox", { name: "Рівень підпису" })).toHaveTextContent(cadesLevels[0] ?? "");
        // The algorithm is every signer's own choice when signing, never the route's.
        expect(screen.queryByRole("combobox", { name: "Алгоритм підпису" })).not.toBeInTheDocument();

        // ASiC: the type is the signature inside the container, and it decides the levels.
        await chooseFormat(page.user, "ASiC-E");
        expect(await optionsOf(page.user, "Формат підпису в контейнері")).toEqual(["CAdES", "XAdES"]);
        expect(screen.getByRole("combobox", { name: "Формат підпису в контейнері" })).toHaveTextContent("XAdES");
        expect(await optionsOf(page.user, "Рівень підпису")).toEqual(xadesLevels);
        expect(screen.getByRole("combobox", { name: "Рівень підпису" })).toHaveTextContent(xadesLevels[1] ?? "");
        await chooseOption(page.user, "Формат підпису в контейнері", "CAdES");
        expect(await optionsOf(page.user, "Рівень підпису")).toEqual(cadesLevels);
        expect(screen.getByRole("combobox", { name: "Рівень підпису" })).toHaveTextContent(cadesLevels[0] ?? "");

        await chooseFormat(page.user, "CAdES");
        await chooseOption(page.user, "Розміщення підпису", "Підпис та дані в окремих файлах (detached)");
        await chooseOption(page.user, "Рівень підпису", cadesLevels[3] ?? "");
        await page.user.click(screen.getByRole("button", { name: "Зберегти чернетку" }));

        expect(await screen.findByText("Чернетку збережено")).toBeInTheDocument();
        const form = created[0]?.body as FormData;
        expect(form.get("signatureFormat")).toBe("CAdES");
        expect(form.get("signaturePackaging")).toBe("Detached");
        expect(form.get("signatureLevel")).toBe("T");
    });

    it("narrows the signature for recipients in the EU, promises no recognition there and sends the choice", async () => {
        const created = mockApi("post", "/api/v1/documents", { id: "doc-9" });
        const page = renderNew();
        await screen.findByRole("heading", { name: "Новий документ" });
        await page.user.upload(fileInput(), new File(["PK"], "Grafik.docx"));
        await openSignature(page);

        await page.user.click(screen.getByRole("checkbox", { name: /^Для отримувачів у ЄС/ }));
        expect(screen.getByText(/Кабінет цього не обіцяє/)).toBeInTheDocument();
        expect(await formatsOffered(page.user)).toEqual(["ASiC-E"]);
        expect(screen.queryByRole("combobox", { name: "Формат підпису в контейнері" })).not.toBeInTheDocument();
        expect(await optionsOf(page.user, "Рівень підпису")).toEqual(xadesLevels.slice(0, 2));
        await page.user.click(screen.getByRole("button", { name: "Зберегти чернетку" }));

        expect(await screen.findByText("Чернетку збережено")).toBeInTheDocument();
        const form = created[0]?.body as FormData;
        expect(form.get("signatureFormat")).toBe("AsicE");
        expect(form.get("signatureLevel")).toBe("B-LT");
        expect(form.get("signatureInternational")).toBe("true");
    });

    it("offers the signature for recipients in the EU when a person with a key issued there is on the route", async () => {
        mockApi("get", "/api/v1/external-signing/info", {
            siteUrl: "https://odc.example",
            senderDomain: "odc.example",
            externalSigning: true,
            publicSigning: false,
            europeanSigners: true,
        });
        const created = mockApi("post", "/api/v1/documents", { id: "doc-9" });
        const page = renderNew();
        await screen.findByRole("heading", { name: "Новий документ" });
        await page.user.upload(fileInput(), new File(["%PDF"], "Dohovir.pdf", { type: "application/pdf" }));
        await page.user.click(screen.getByRole("button", { name: "Запросити зовнішнього підписанта" }));
        await page.user.type(await screen.findByRole("textbox", { name: /Прізвище, ім'я/ }), "Мельник Анна");
        await page.user.type(screen.getByRole("textbox", { name: /Електронна пошта/ }), "anna@example.com");
        await page.user.click(await screen.findByRole("radio", { name: /Ключ видано в ЄС/ }));
        await page.user.type(screen.getByRole("textbox", { name: /Ідентифікатор із сертифіката/ }), "PNOEE-38001085718");
        await page.user.click(screen.getByRole("button", { name: "Додати до маршруту" }));

        expect(await screen.findByText("Оберіть підпис для отримувачів у ЄС")).toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Обрати підпис для отримувачів у ЄС" }));
        expect(screen.queryByText("Оберіть підпис для отримувачів у ЄС")).not.toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Зберегти чернетку" }));

        expect(await screen.findByText("Чернетку збережено")).toBeInTheDocument();
        expect((created[0]?.body as FormData).get("signatureInternational")).toBe("true");
    });

    it("warns that the choice of the EU annuls the signatures already made", async () => {
        const page = renderExisting(rejected);
        await screen.findByRole("heading", { name: "Редагування документа" });
        await openSignature(page);
        await page.user.click(screen.getByRole("checkbox", { name: /^Для отримувачів у ЄС/ }));

        expect(screen.getByText(/Наявні підписи зроблено без вимоги для отримувачів у ЄС/)).toBeInTheDocument();
    });

    it("sends the level of the signature inside an ASiC container", async () => {
        const created = mockApi("post", "/api/v1/documents", { id: "doc-9" });
        const page = renderNew();
        await screen.findByRole("heading", { name: "Новий документ" });
        await page.user.upload(fileInput(), new File(["PK"], "Grafik.docx"));
        await openSignature(page);

        await chooseFormat(page.user, "ASiC-E");
        // ASiC-E holds XAdES unless the author chooses CAdES.
        expect(screen.getByRole("combobox", { name: "Формат підпису в контейнері" })).toHaveTextContent("XAdES");
        await chooseOption(page.user, "Формат підпису в контейнері", "CAdES");
        await chooseOption(page.user, "Рівень підпису", cadesLevels[2] ?? "");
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
        await chooseOption(page.user, "Рівень підпису", /^PAdES-B-LTA/);
        expect(screen.queryByText("Підписи буде анульовано")).not.toBeInTheDocument();

        await chooseFormat(page.user, "ASiC-E");
        expect(screen.getByText("Підписи буде анульовано")).toBeInTheDocument();
        // The file is the same: nothing speaks of a former one.
        expect(screen.queryByText(/Підписи накладено на попередній файл/)).not.toBeInTheDocument();
        expect(screen.queryByText("Підпис збережеться")).not.toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));

        expect(await screen.findByText("Зміни збережено")).toBeInTheDocument();
        expect((updated[0]?.body as FormData).get("signatureFormat")).toBe("AsicE");
    });

    it("keeps an ASiC-S route an earlier version set and says its signatures stay apart", async () => {
        const updated = mockApi("put", "/api/v1/documents/{id}", 204);
        const page = renderExisting({
            ...rejected,
            signature: { format: "AsicS", packaging: "Enveloped", level: "XL-CSK", international: false },
        });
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
            signature: { format: "XAdES", packaging: "Detached", level: "B-LT", international: false },
            file: {
                fileName: "nakaz.docx",
                contentType: "application/octet-stream",
                size: 2048,
                sha256: "aa",
                isPdf: false,
                isTextTruncated: false,
            },
        });
        await screen.findByRole("heading", { name: "Редагування документа" });
        await openSignature(page);
        expectFormat("XAdES");
        expect(await optionsOf(page.user, "Розміщення підпису")).toEqual([
            "Підпис та дані в окремих файлах (detached)",
            "Підпис та дані в одному файлі (enveloped)",
        ]);

        // Enveloped puts the signature inside an XML document: a .docx cannot take it, and the route is not saved.
        await chooseOption(page.user, "Розміщення підпису", "Підпис та дані в одному файлі (enveloped)");
        expect(screen.getByText(/вкладається в сам документ XML\. Оберіть файл XML/)).toBeInTheDocument();
        expect(screen.getByRole("combobox", { name: "Розміщення підпису" })).toHaveAttribute("aria-invalid", "true");
        expect(screen.getByRole("button", { name: "Зберегти зміни" })).toBeDisabled();
        expect(screen.getByRole("button", { name: "Зберегти й надіслати на підпис" })).toBeDisabled();

        // An XML document takes it.
        await page.user.upload(fileInput(), new File(["<order/>"], "nakaz.xml", { type: "application/xml" }));
        expect(screen.queryByText(/Оберіть файл XML/)).not.toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));

        expect(await screen.findByText("Зміни збережено")).toBeInTheDocument();
        const form = updated[0]?.body as FormData;
        expect(form.get("signatureFormat")).toBe("XAdES");
        expect(form.get("signaturePackaging")).toBe("Enveloped");
    });

    it("warns that another signature inside an ASiC container annuls the signatures, another level does not", async () => {
        const page = renderExisting({
            ...rejected,
            signature: { format: "AsicE", packaging: "Enveloped", level: "B-LT", international: false },
        });
        await screen.findByRole("heading", { name: "Редагування документа" });
        await openSignature(page);
        expectFormat("ASiC-E");
        expect(screen.getByRole("combobox", { name: "Формат підпису в контейнері" })).toHaveTextContent("XAdES");

        await chooseOption(page.user, "Рівень підпису", xadesLevels[0] ?? "");
        expect(screen.queryByText("Підписи буде анульовано")).not.toBeInTheDocument();

        await chooseOption(page.user, "Формат підпису в контейнері", "CAdES");
        expect(screen.getByText("Підписи буде анульовано")).toBeInTheDocument();

        await chooseOption(page.user, "Формат підпису в контейнері", "XAdES");
        expect(screen.queryByText("Підписи буде анульовано")).not.toBeInTheDocument();
    });

    it("warns that taking off one signer of a cumulative route annuls the signatures of all", async () => {
        const page = renderExisting({ ...rejected, signedBy: ["u-1", "u-2"] });
        await screen.findByRole("heading", { name: "Редагування документа" });
        expect(screen.getAllByText("Підпис збережеться")).toHaveLength(2);

        await page.user.click(screen.getAllByRole("button", { name: "Прибрати" })[0] as HTMLElement);

        expect(screen.getByText("Усі підписи буде анульовано")).toBeInTheDocument();
        expect(screen.getByText(/підписи цього документа зібрано в одному файлі/)).toBeInTheDocument();
        expect(screen.queryByText("Частину підписів буде анульовано")).not.toBeInTheDocument();
        expect(screen.queryByText("Підпис збережеться")).not.toBeInTheDocument();
    });

    it("warns that a route of separate signatures loses only those of the people taken off", async () => {
        const page = renderExisting({
            ...rejected,
            signature: { format: "XAdES", packaging: "Detached", level: "B-LT", international: false },
            signedBy: ["u-1", "u-2"],
        });
        await screen.findByRole("heading", { name: "Редагування документа" });

        await page.user.click(screen.getAllByRole("button", { name: "Прибрати" })[0] as HTMLElement);

        expect(screen.getByText("Частину підписів буде анульовано")).toBeInTheDocument();
        expect(screen.getByText(/Підписи тих, хто вже не підписує за маршрутом \(1\)/)).toBeInTheDocument();
        expect(screen.queryByText("Усі підписи буде анульовано")).not.toBeInTheDocument();
        expect(screen.getAllByText("Підпис збережеться")).toHaveLength(1);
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
        expect(
            await screen.findByText("Цей тип файлу не підтримується. Оберіть PDF, документ Office, зображення або архів ZIP."),
        ).toBeInTheDocument();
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
        await page.user.click(screen.getAllByRole("button", { name: "Перемістити етап 1 нижче" })[0] as HTMLElement);
        const route = screen.getByRole("list", { name: "Етапи маршруту" });
        expect(within(route).getAllByRole("listitem")[0]).toHaveTextContent("Петро Шевчук");
        await page.user.click(screen.getAllByRole("button", { name: "Прибрати" })[1] as HTMLElement);
        expect(screen.getByText("Усі підписи буде анульовано")).toBeInTheDocument();

        await page.user.click(screen.getByRole("button", { name: "Зберегти й надіслати на підпис" }));
        expect(await screen.findByText("Зміни збережено, документ надіслано на підпис")).toBeInTheDocument();
        expect(await navigatedTo()).toBe("/documents/doc-1");
        const form = updated[0]?.body as FormData;
        expect(routeOf(form)).toEqual([["u-2 Sign"]]);
        expect(form.get("typeId")).toBe(typeIds.order);
        expect(form.get("file")).toBeNull();
    });

    it("puts two people into one stage and gives them roles", async () => {
        const updated = mockApi("put", "/api/v1/documents/{id}", 204);
        const page = renderExisting(rejected);
        await screen.findByRole("heading", { name: "Редагування документа" });
        await page.user.click(screen.getAllByRole("button", { name: "На етап раніше" })[1] as HTMLElement);
        expect(screen.getByText("у будь-якому порядку")).toBeInTheDocument();
        expect(screen.queryByRole("heading", { name: "Етап 2" })).not.toBeInTheDocument();
        await chooseOption(page.user, "Що має зробити Петро Шевчук", "Погоджує");
        // Only the signature of a signer is kept or lost: the other person had none.
        expect(screen.getAllByText("Підпис збережеться")).toHaveLength(1);
        expect(screen.queryByText("Усі підписи буде анульовано")).not.toBeInTheDocument();

        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));
        expect(await screen.findByText("Зміни збережено")).toBeInTheDocument();
        expect(routeOf(updated[0]?.body as FormData)).toEqual([["u-1 Sign", "u-2 Approve"]]);
    });

    it("warns that a signer given another role loses the signature", async () => {
        const page = renderExisting(rejected);
        await screen.findByRole("heading", { name: "Редагування документа" });

        await chooseOption(page.user, "Що має зробити Ірина Коваль", "Погоджує");

        expect(screen.getByText("Усі підписи буде анульовано")).toBeInTheDocument();
        expect(screen.queryByText("Підпис збережеться")).not.toBeInTheDocument();
    });

    it("sends a document nobody signs along its route, without a format of a signature", async () => {
        const created = mockApi("post", "/api/v1/documents", { id: "doc-9" });
        const searched = mockApi("get", "/api/v1/documents/signers", [person("u-1", "Ірина Коваль")]);
        const page = renderNew();
        await screen.findByRole("heading", { name: "Новий документ" });
        await page.user.upload(fileInput(), new File(["%PDF"], "Grafik.pdf", { type: "application/pdf" }));

        await chooseOption(page.user, "Що має зробити", "Отримує копію");
        await addSigner(page, "Ірина Коваль");
        expect(searched.at(-1)?.query.get("role")).toBe("Inform");
        // A copy asks nobody for anything: there is nothing to send the document for.
        expect(screen.getByRole("button", { name: "Створити й надіслати за маршрутом" })).toBeDisabled();
        await chooseOption(page.user, "Що має зробити Ірина Коваль", "Погоджує");
        expect(screen.queryByText("Формат підпису для всіх підписантів")).not.toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Створити й надіслати за маршрутом" }));

        expect(await screen.findByText("Документ створено й надіслано за маршрутом")).toBeInTheDocument();
        expect(routeOf(created[0]?.body as FormData)).toEqual([["u-1 Approve"]]);
    });

    it("unfolds the settings of the signature when the chosen type does not suit a new file", async () => {
        const page = renderExisting({
            ...rejected,
            signature: { format: "XAdES", packaging: "Enveloped", level: "B-LT", international: false },
            signedBy: [],
            file: { fileName: "nakaz.xml", contentType: "application/xml", size: 2048, sha256: "aa", isPdf: false, isTextTruncated: false },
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
        expect(screen.getByText("Усі підписи буде анульовано")).toBeInTheDocument();
        expect(screen.getByText(/Після збереження 1 підпис буде анульовано/)).toBeInTheDocument();
        expect(screen.queryByText("Підпис збережеться")).not.toBeInTheDocument();

        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));
        expect(await screen.findByText("Зміни збережено")).toBeInTheDocument();
        await waitFor(() => expect((updated[0]?.body as FormData).get("submit")).toBe("false"));
        expect(((updated[0]?.body as FormData).get("file") as File).name).toBe("nakaz-2.pdf");
    });

    it("names the revision it was opened with, even when the document was read again since", async () => {
        const updated = mockApi("put", "/api/v1/documents/{id}", 204);
        const page = renderExisting(rejected);
        await page.user.type(await screen.findByRole("textbox", { name: /Назва/ }), " 2027");
        const again = mockApi("get", "/api/v1/documents/{id}/edit", { ...rejected, title: "Інша назва", revision: 4 });
        await act(() => page.queryClient.invalidateQueries({ queryKey: ["documents", "edit"] }));
        expect(again).toHaveLength(1);

        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));

        await waitFor(() => expect(updated).toHaveLength(1));
        expect((updated[0]?.body as FormData).get("revision")).toBe("3");
    });

    it("keeps what was entered when the document was changed elsewhere, and loads the newer version only once agreed", async () => {
        const answers = [problem(409, "concurrency", "Дані щойно змінив інший користувач."), new Response(null, { status: 204 })];
        const updated = mockApi("put", "/api/v1/documents/{id}", () => answers.shift() as Response);
        const page = renderExisting(rejected);
        await page.user.type(await screen.findByRole("textbox", { name: /Назва/ }), " 2027");
        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));

        expect(await screen.findByText("Документ змінено в іншому місці")).toBeInTheDocument();
        // The explanation with the way on stands in the form: a toast of the same would only repeat it.
        expect(screen.queryByText("Дані щойно змінив інший користувач.")).not.toBeInTheDocument();
        expect(screen.getByRole("textbox", { name: /Назва/ })).toHaveValue("Наказ про відпустки 2027");

        const read = mockApi("get", "/api/v1/documents/{id}/edit", { ...rejected, title: "Наказ із телефона", revision: 4 });
        await page.user.click(screen.getByRole("button", { name: "Завантажити актуальну версію" }));
        await answerQuestion(page.user, "Скасувати");
        expect(read).toHaveLength(0);
        expect(screen.getByRole("textbox", { name: /Назва/ })).toHaveValue("Наказ про відпустки 2027");

        await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
        await page.user.click(screen.getByRole("button", { name: "Завантажити актуальну версію" }));
        await answerQuestion(page.user, "Завантажити актуальну версію");
        await waitFor(() => expect(screen.getByRole("textbox", { name: /Назва/ })).toHaveValue("Наказ із телефона"));
        expect(screen.queryByText("Документ змінено в іншому місці")).not.toBeInTheDocument();

        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));
        expect(await screen.findByText("Зміни збережено")).toBeInTheDocument();
        expect(updated.map(({ body }) => (body as FormData).get("revision"))).toEqual(["3", "4"]);
    });

    it("opens the card when the newer version can no longer be changed", async () => {
        mockApi("put", "/api/v1/documents/{id}", problem(409, "concurrency"));
        const page = renderExisting(rejected);
        await page.user.type(await screen.findByRole("textbox", { name: /Назва/ }), " 2027");
        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));
        const load = await screen.findByRole("button", { name: "Завантажити актуальну версію" });

        mockApi("get", "/api/v1/documents/{id}/edit", () => problem(409, "conflict", "Документ уже надіслано."));
        await page.user.click(load);
        await answerQuestion(page.user, "Завантажити актуальну версію");

        expect(await screen.findByText("Документ уже надіслано.")).toBeInTheDocument();
        expect(await navigatedTo()).toBe("/documents/doc-1");
    });

    it("keeps the open form when the document, read again, can no longer be changed", async () => {
        const page = renderExisting(rejected);
        await page.user.type(await screen.findByRole("textbox", { name: /Назва/ }), " 2027");
        const again = mockApi("get", "/api/v1/documents/{id}/edit", () => problem(409, "conflict", "Документ уже надіслано."));

        await act(() => page.queryClient.invalidateQueries({ queryKey: ["documents", "edit"] }));

        expect(again).toHaveLength(1);
        expect(screen.getByRole("textbox", { name: /Назва/ })).toHaveValue("Наказ про відпустки 2027");
        expect(screen.queryByText("Документ не можна змінити")).not.toBeInTheDocument();
    });

    it("says when a document cannot be changed", async () => {
        renderExisting(problem(404, "not_found", "Документ не знайдено."));

        expect(await screen.findByText("Документ не можна змінити")).toBeInTheDocument();
        expect(screen.getByText("Документ не знайдено.")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До документа" })).toHaveAttribute("href", "/documents/doc-1");
    });
});

/** Three people, one after another, signing in a format of their own. */
const orders = makeRoute({
    id: "r-1",
    name: "Кадрові накази",
    stages: inTurn(makeRouteMember("u-1", "Коваль Ірина"), makeRouteMember("u-2", "Шевчук Петро"), makeRouteMember("u-3", "Бондар Олег")),
    signature: { format: "AsicE", packaging: "Enveloped", level: "B-LT", international: false },
});

/** The committee of the whole organization; one of its people was blocked. */
const committee = makeRoute({
    id: "r-2",
    name: "Комісія",
    isShared: true,
    canEdit: false,
    stages: [
        {
            participants: [
                makeRouteMember("u-4", "Мельник Анна"),
                makeRouteMember("u-5", "Савченко Іван"),
                makeRouteMember("u-6", "Лисенко Марія", false),
            ],
            daysLimit: null,
            conditions: [],
        },
    ],
});

/**
 * The names on the route of the form, in its order.
 * @returns The names.
 */
function onRoute(): string[] {
    return screen
        .queryAllByRole("button", { name: "Прибрати" })
        .map((button) => button.closest("li")?.querySelector("strong, span > span")?.textContent ?? "");
}

describe("saved routes in the editor", () => {
    it("fills the route with one press and brings the former one back", async () => {
        const created = mockApi("post", "/api/v1/documents", { id: "doc-9" });
        const page = renderNew([unit], [orders, committee]);
        const quick = await screen.findByRole("region", { name: "Збережені маршрути" });
        expect(within(quick).getAllByRole("listitem")).toHaveLength(2);
        // What the organization offers to everyone stands first.
        expect(
            within(quick)
                .getAllByRole("heading", { level: 4 })
                .map((title) => title.textContent),
        ).toEqual(["Базові маршрути організації", "Мої маршрути"]);

        await page.user.click(within(quick).getByRole("button", { name: /Кадрові накази/ }));
        expect(onRoute()).toEqual(["Коваль Ірина", "Шевчук Петро", "Бондар Олег"]);
        const line = screen.getByRole("group", { name: "Обраний маршрут" });
        await waitFor(() => expect(line).toHaveFocus());
        expect(line).toHaveTextContent("Збережений маршрут");
        // Nothing to save: the form holds the very route.
        expect(screen.queryByRole("button", { name: "Зберегти як маршрут" })).not.toBeInTheDocument();
        expect(screen.queryByRole("region", { name: "Збережені маршрути" })).not.toBeInTheDocument();

        await page.user.click(within(line).getByRole("button", { name: "Скасувати вибір" }));
        expect(onRoute()).toEqual([]);
        await page.user.click(
            within(await screen.findByRole("region", { name: "Збережені маршрути" })).getByRole("button", { name: /Кадрові накази/ }),
        );
        await page.user.upload(fileInput(), new File(["%PDF"], "Grafik.pdf", { type: "application/pdf" }));
        await page.user.click(screen.getByRole("button", { name: "Створити й надіслати на підпис" }));

        expect(await screen.findByText("Документ створено й надіслано на підпис")).toBeInTheDocument();
        const form = created[0]?.body as FormData;
        expect(routeOf(form)).toEqual([["u-1 Sign"], ["u-2 Sign"], ["u-3 Sign"]]);
        expect(form.get("signatureFormat")).toBe("AsicE");
    });

    it("names those of a route who may not take part and leaves them out", async () => {
        const page = renderNew([unit], [committee]);
        await page.user.click(await screen.findByRole("button", { name: /Комісія.*Не можуть взяти участь: 1/ }));

        expect(onRoute()).toEqual(["Мельник Анна", "Савченко Іван"]);
        expect(screen.getByText(/Зараз не можуть взяти участь у маршруті: Лисенко Марія/)).toBeInTheDocument();
        expect(screen.getByText("у будь-якому порядку")).toBeInTheDocument();
        // A base route of the organization is not theirs to update.
        expect(screen.getByRole("group", { name: "Обраний маршрут" })).toHaveTextContent("Змінено в цьому документі");
        expect(screen.queryByRole("button", { name: "Оновити маршрут" })).not.toBeInTheDocument();
    });

    it("replaces the route from the dialog, with a search among many routes", async () => {
        const many = Array.from({ length: 6 }, (_, index) =>
            makeRoute({ id: `m-${index}`, name: `Маршрут ${index}`, stages: inTurn(makeRouteMember(`x-${index}`, `Особа Номер${index}`)) }),
        );
        mockApi("get", "/api/v1/documents/signers", [person("u-1", "Ірина Коваль")]);
        const page = renderNew([unit], [...many, committee]);
        await screen.findByRole("region", { name: "Збережені маршрути" });
        await addSigner(page, "Ірина Коваль");
        expect(onRoute()).toEqual(["Ірина Коваль"]);

        await page.user.click(screen.getByRole("button", { name: "Обрати збережений маршрут" }));
        const dialog = screen.getByRole("heading", { name: "Збережені маршрути" }).closest("dialog") as HTMLElement;
        expect(within(dialog).getByRole("heading", { name: "Мої маршрути" })).toBeInTheDocument();
        await page.user.type(within(dialog).getByRole("searchbox"), "Савченко");
        await waitFor(() => expect(within(dialog).getAllByRole("listitem")).toHaveLength(1));
        await page.user.click(within(dialog).getByRole("button", { name: /Комісія/ }));
        expect(onRoute()).toEqual(["Мельник Анна", "Савченко Іван"]);

        await page.user.click(screen.getByRole("button", { name: "Скасувати вибір" }));
        expect(onRoute()).toEqual(["Ірина Коваль"]);
    });

    it("saves the route of the document", async () => {
        const saved = mockApi("post", "/api/v1/saved-routes", { id: "r-9" });
        mockApi("get", "/api/v1/documents/signers", [person("u-1", "Ірина Коваль")]);
        const page = renderNew();
        await screen.findByRole("heading", { name: "Новий документ" });
        await addSigner(page, "Ірина Коваль");
        expect(screen.queryByRole("button", { name: "Обрати збережений маршрут" })).not.toBeInTheDocument();

        await page.user.click(screen.getByRole("button", { name: "Зберегти як маршрут" }));
        const dialog = screen.getByRole("heading", { name: "Зберегти маршрут?" }).closest("dialog") as HTMLElement;
        // A form inside a form is submitted by the browser itself, which loads the page anew and loses the document.
        expect(document.querySelector("form form")).toBeNull();
        await page.user.click(within(dialog).getByRole("button", { name: "Зберегти маршрут" }));
        expect(within(dialog).getByRole("alert")).toHaveTextContent("Вкажіть назву маршруту.");
        await page.user.type(within(dialog).getByRole("textbox", { name: /Назва маршруту/ }), "Накази");
        await page.user.click(within(dialog).getByText("Базовий"));
        mockApi("get", "/api/v1/saved-routes", [
            makeRoute({ id: "r-9", name: "Накази", isShared: true, stages: inTurn(makeRouteMember("u-1", "Ірина Коваль")) }),
        ]);
        await page.user.click(within(dialog).getByRole("button", { name: "Зберегти маршрут" }));

        expect(await screen.findByText("Маршрут збережено")).toBeInTheDocument();
        // The usual format of the file's type is not written down, so the route suits any file.
        expect(saved[0]?.body).toEqual({
            name: "Накази",
            isShared: true,
            signatureFormat: null,
            signaturePackaging: null,
            signatureLevel: null,
            signatureInternational: false,
            stages: [{ participants: [{ userId: "u-1", role: "Sign" }] }],
        });
        expect(await screen.findByRole("group", { name: "Обраний маршрут" })).toHaveTextContent("Накази");
    });

    it("replaces a route of the same name and shows the server's refusal", async () => {
        const updated = mockApi("put", "/api/v1/saved-routes/{id}", problem(400, "validation", "Деяких підписантів заблоковано."));
        mockApi("get", "/api/v1/documents/signers", [person("u-7", "Ірина Нова")]);
        const page = renderNew([unit], [orders], { permissions: ["documents.view", "documents.create"] });
        await screen.findByRole("region", { name: "Збережені маршрути" });
        await addSigner(page, "Ірина Нова");
        await page.user.click(screen.getByRole("button", { name: "Зберегти як маршрут" }));
        const dialog = screen.getByRole("heading", { name: "Зберегти маршрут?" }).closest("dialog") as HTMLElement;
        // Whoever may not keep base routes saves for themselves and is not asked.
        expect(within(dialog).queryByText("Базовий")).not.toBeInTheDocument();
        await page.user.type(within(dialog).getByRole("textbox", { name: /Назва маршруту/ }), "кадрові накази");
        expect(within(dialog).getByText("Маршрут із такою назвою вже є: його буде замінено.")).toBeInTheDocument();
        await page.user.click(within(dialog).getByRole("button", { name: "Замінити маршрут" }));

        expect(await within(dialog).findByRole("alert")).toHaveTextContent("Деяких підписантів заблоковано.");
        expect(updated[0]?.path).toBe("/api/v1/saved-routes/r-1");
    });

    it("writes the changed route back into the saved one, a base one after a question", async () => {
        const updated = mockApi("put", "/api/v1/saved-routes/{id}", 204);
        const shared = { ...orders, isShared: true };
        const page = renderNew([unit], [shared], { url: "/documents/new?route=r-1" });
        const line = await screen.findByRole("group", { name: "Обраний маршрут" });
        // The page was opened with the route: there is nothing to go back to.
        expect(within(line).queryByRole("button")).not.toBeInTheDocument();

        await page.user.click(screen.getByRole("button", { name: "Перемістити етап 3 вище" }));
        expect(onRoute()).toEqual(["Коваль Ірина", "Бондар Олег", "Шевчук Петро"]);
        expect(screen.getByText("Етап 3 тепер етап 2")).toBeInTheDocument();
        await page.user.click(within(line).getByRole("button", { name: "Оновити маршрут" }));
        const question = (await screen.findByRole("heading", { name: "Оновити базовий маршрут?" })).closest("dialog") as HTMLElement;
        await page.user.click(within(question).getByRole("button", { name: "Оновити маршрут" }));

        expect(await screen.findByText("Маршрут оновлено")).toBeInTheDocument();
        expect(updated[0]?.body).toMatchObject({
            name: "Кадрові накази",
            isShared: true,
            stages: ["u-1", "u-3", "u-2"].map((userId) => ({ participants: [{ userId, role: "Sign" }] })),
            signatureFormat: "AsicE",
        });
    });

    it("never changes the format of a document that has signatures", async () => {
        const updated = mockApi("put", "/api/v1/documents/{id}", 204);
        const page = renderExisting(rejected, [orders]);
        await page.user.click(await screen.findByRole("button", { name: "Обрати збережений маршрут" }));
        await page.user.click(screen.getByRole("button", { name: /Кадрові накази/ }));
        expect(screen.queryByText("Підписи буде анульовано")).not.toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));

        expect(await screen.findByText("Зміни збережено")).toBeInTheDocument();
        const form = updated[0]?.body as FormData;
        expect(form.get("signatureFormat")).toBe("PAdES");
        expect(routeOf(form)).toEqual([["u-1 Sign"], ["u-2 Sign"], ["u-3 Sign"]]);
    });

    describe("with annexes", () => {
        /**
         * Fills in a new document with two annexes and sends it.
         * @returns The page.
         */
        async function sendWithAnnexes(): Promise<void> {
            mockApi("get", "/api/v1/documents/signers", [person("u-1", "Ірина Коваль")]);
            const page = renderNew();
            await screen.findByRole("heading", { name: "Новий документ" });
            await page.user.upload(fileInput(), new File(["%PDF"], "Договір.pdf", { type: "application/pdf" }));
            const annexes = screen.getByText("Додати додатки").closest("label")?.querySelector('input[type="file"]');
            fireEvent.change(annexes as HTMLInputElement, {
                target: { files: [new File(["%PDF"], "Кошторис.pdf"), new File(["%PDF"], "Графік.pdf")] },
            });
            expect(screen.getByRole("textbox", { name: /Назва додатка 1/ })).toHaveValue("Кошторис");
            await addSigner(page, "Ірина Коваль");
            await page.user.click(screen.getByRole("button", { name: "Створити й надіслати на підпис" }));
        }

        it("creates a draft, adds the annexes and only then sends the document", async () => {
            const created = mockApi("post", "/api/v1/documents", { id: "doc-9" });
            let count = 0;
            const added = mockApi("post", "/api/v1/documents/{id}/annexes", () => Response.json({ id: `a-${(count += 1)}` }));
            const sent = mockApi("put", "/api/v1/documents/{id}/status", 204);
            await sendWithAnnexes();

            expect(await screen.findByText("Документ створено й надіслано на підпис")).toBeInTheDocument();
            expect(await navigatedTo()).toBe("/documents/doc-9");
            expect((created[0]?.body as FormData).get("submit")).toBe("false");
            expect(added.map(({ body }) => (body as FormData).get("title"))).toEqual(["Кошторис", "Графік"]);
            expect(sent[0]?.body).toEqual({
                status: "InSigning",
                revision: 1,
                annexRevisions: [
                    { id: "a-1", revision: 1 },
                    { id: "a-2", revision: 1 },
                ],
            });
        });

        it("names the annexes the form shows only when the change sends the document", async () => {
            mockApi("get", "/api/v1/documents/{id}/annexes", [makeAnnex("a", { status: "Rejected", revision: 5 })]);
            const updated = mockApi("put", "/api/v1/documents/{id}", 204);
            const { user } = renderExisting(rejected);

            await screen.findByText("Наказ a");
            await user.click(screen.getByRole("button", { name: "Зберегти й надіслати на підпис" }));

            await waitFor(() => expect(updated).toHaveLength(1));
            const form = updated[0]?.body as FormData;
            expect([form.get("submit"), form.get("revision")]).toEqual(["true", "3"]);
            expect([form.get("annexRevisions[0].id"), form.get("annexRevisions[0].revision")]).toEqual(["a", "5"]);
        });

        it("keeps the draft and opens it when an annex is refused", async () => {
            mockApi("post", "/api/v1/documents", { id: "doc-9" });
            mockApi("post", "/api/v1/documents/{id}/annexes", problem(400, "file_content_mismatch", "Вміст файлу не відповідає типу."));
            const sent = mockApi("put", "/api/v1/documents/{id}/status", 204);
            await sendWithAnnexes();

            expect(
                await screen.findByText(
                    "Документ збережено як чернетку, але додано не всі додатки (0 з 2). Вміст файлу не відповідає типу.",
                ),
            ).toBeInTheDocument();
            expect(await navigatedTo()).toBe("/documents/doc-9/edit");
            expect(sent).toHaveLength(0);
        });
    });
});
