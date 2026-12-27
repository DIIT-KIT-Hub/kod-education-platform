import { screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it } from "vitest";
import { Permissions } from "@/shared/session/session";
import { captureDownloads } from "@/test/downloads";
import { makePage, makeUser, type Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { file, mockApi, problem } from "@/test/server";
import { chooseOption } from "@/test/signing";
import { ContractsPage } from "./ContractsPage";

/**
 * A row of the register.
 * @param changes What differs.
 * @returns The contract.
 */
function makeItem(changes: Partial<Schemas["ContractListItemDto"]> = {}): Schemas["ContractListItemDto"] {
    return {
        documentId: "doc-1",
        registrationNumber: "2026/000007",
        title: "Договір постачання",
        number: "15/П",
        subject: "Постачання паперу",
        counterparties: ["ТОВ «Папір»"],
        amount: 12500.5,
        currency: "UAH",
        includesVat: true,
        signedOn: "2026-01-10",
        startsOn: "2026-01-15",
        endsOn: "2027-12-31",
        prolongation: "None",
        noticeOn: null,
        state: "Active",
        disagreements: "None",
        responsible: { id: "u-2", fullName: "Шевчук Петро", photoId: null },
        unit: "Відділ постачання",
        ...changes,
    };
}

/**
 * Renders the register.
 * @param items The rows.
 * @param url The address.
 * @param user The person.
 * @returns The page with the recorded readings.
 */
function renderRegister(items: Schemas["ContractListItemDto"][], url = "/contracts", user = makeUser()) {
    const calls = mockApi("get", "/api/v1/contracts", makePage(items));
    return { calls, ...renderPage(<ContractsPage />, { path: "/contracts", url, user }) };
}

beforeEach(() => {
    mockApi("get", "/api/v1/contracts/totals", [
        { currency: "EUR", amount: 700, count: 1 },
        { currency: "UAH", amount: 12500.5, count: 3 },
    ]);
    mockApi("get", "/api/v1/contracts/units", [{ id: "unit-1", name: "Відділ постачання", code: "SUP", isOrganization: false, depth: 1 }]);
});

describe("ContractsPage", () => {
    it("lists the contracts with their terms and the sums of each currency", async () => {
        renderRegister([
            makeItem(),
            makeItem({ documentId: "doc-2", subject: "Оренда", endsOn: null, amount: null, currency: null, responsible: null }),
            makeItem({ documentId: "doc-3", subject: "Охорона", prolongation: "Automatic", noticeOn: "2027-12-01", state: "Expiring" }),
        ]);

        const link = await screen.findByRole("link", { name: /Постачання паперу/ });
        expect(link).toHaveAttribute("href", "/documents/doc-1#contract");
        const row = within(link.closest("tr") as HTMLElement);
        expect(row.getByText("ТОВ «Папір»")).toBeInTheDocument();
        expect(row.getByText("31.12.2027")).toBeInTheDocument();
        expect(row.getByText("Діє")).toBeInTheDocument();
        expect(screen.getByText("безстроково")).toBeInTheDocument();
        expect(screen.getByText("Продовжиться, якщо не відмовитися до 01.12.2027")).toBeInTheDocument();
        expect(await screen.findByText(/3 договори/)).toBeInTheDocument();
        expect(screen.getByText(/1 договір/)).toBeInTheDocument();
    });

    it("sorts by every column", async () => {
        const { calls, user } = renderRegister([makeItem()]);
        await screen.findByRole("link", { name: /Постачання паперу/ });

        const keys = [
            ["Договір", "contract"],
            ["Контрагенти", "counterparties"],
            ["Сума", "amount"],
            ["Укладено", "date"],
            ["Діє до", "end"],
            ["Відповідальна особа", "responsible"],
            ["Статус", "state"],
        ] as const;
        for (const [title, key] of keys) {
            await user.click(screen.getByRole("button", { name: title }));
            await waitFor(() => expect(calls.at(-1)?.query.get("SortBy")).toBe(key));
        }
    });

    it("opens the contract by a press anywhere in its row, with its counterparties in one line of text", async () => {
        const { user } = renderRegister([makeItem({ counterparties: ["ТОВ «Папір»", "АТ «Банк»"] })]);

        await user.click(await screen.findByText("ТОВ «Папір», АТ «Банк»"));
        expect(await navigatedTo()).toBe("/documents/doc-1#contract");
    });

    it("reads the filters of the address, as the home page leads here", async () => {
        const user = makeUser({ id: "user-7", fullName: "Мельник Тарас" });
        const { calls } = renderRegister([makeItem({ state: "Expiring" })], "/contracts?state=Expiring&responsible=user-7", user);

        expect(await screen.findByRole("button", { name: "Прибрати фільтр: Відповідальна особа: Мельник Тарас" })).toBeInTheDocument();
        expect(calls[0]?.query.get("State")).toBe("Expiring");
        expect(calls[0]?.query.get("ResponsibleId")).toBe("user-7");
    });

    it("narrows the list by the term, the amount and the currency and takes a filter off", async () => {
        const { calls, user } = renderRegister([makeItem()]);
        await screen.findByRole("link", { name: /Постачання паперу/ });

        await chooseOption(user, "Коли закінчується", "Закінчуються за 30 дн.");
        await waitFor(() => expect(calls.at(-1)?.query.get("EndsWithin")).toBe("30"));

        await user.click(screen.getByRole("button", { name: "Фільтри" }));
        await user.type(screen.getByRole("textbox", { name: "Сума від" }), "1 000,50{Enter}");
        await waitFor(() => expect(calls.at(-1)?.query.get("AmountFrom")).toBe("1000.5"));
        expect(screen.getByRole("textbox", { name: "Сума від" })).toHaveFocus();
        await chooseOption(user, "Валюта", "EUR");
        await waitFor(() => expect(calls.at(-1)?.query.get("Currency")).toBe("EUR"));

        await user.click(screen.getByRole("button", { name: "Прибрати фільтр: Валюта: EUR" }));
        // The list without the currency was read a moment ago and comes from the cache: the filters in sight tell it.
        await waitFor(() => expect(screen.queryByRole("button", { name: "Прибрати фільтр: Валюта: EUR" })).not.toBeInTheDocument());
        expect(screen.getByRole("button", { name: /^Прибрати фільтр: Сума від: / })).toBeInTheDocument();
        // The term stands in the row and shows its value itself: the button counts only what is behind it.
        expect(screen.getByRole("button", { name: "Фільтри (1)" })).toBeInTheDocument();
        expect(calls.every((call) => call.query.get("EndsWithin") === "30" || !call.query.has("AmountFrom"))).toBe(true);
    });

    it("marks the contracts with disagreements and narrows the list by them", async () => {
        const { calls, user } = renderRegister([
            makeItem({ disagreements: "Raised" }),
            makeItem({ documentId: "doc-2", subject: "Оренда" }),
        ]);
        const link = await screen.findByRole("link", { name: /Постачання паперу/ });
        expect(within(link.closest("tr") as HTMLElement).getByText("Є розбіжності")).toBeInTheDocument();
        expect(screen.getAllByText("Є розбіжності")).toHaveLength(1);

        await user.click(screen.getByRole("button", { name: "Фільтри" }));
        await chooseOption(user, "Розбіжності", "Не врегульовано");
        await waitFor(() => expect(calls.at(-1)?.query.get("Disagreements")).toBe("Raised"));
        expect(screen.getByRole("button", { name: "Прибрати фільтр: Розбіжності не врегульовано" })).toBeInTheDocument();
    });

    it("finds a counterparty only for whoever reads their directory", async () => {
        const reader = makeUser({ permissions: [Permissions.documentsView] });
        const { user } = renderRegister([makeItem()], "/contracts", reader);

        await user.click(await screen.findByRole("button", { name: "Фільтри" }));

        expect(screen.getByRole("textbox", { name: "Сума від" })).toBeInTheDocument();
        expect(screen.queryByText("Контрагент")).not.toBeInTheDocument();
    });

    it("exports what the filters leave", async () => {
        const saved = captureDownloads();
        const calls = mockApi("post", "/api/v1/contracts/exports", () => file("contracts.xlsx"));
        const { user } = renderRegister([makeItem()], "/contracts?state=Active&sortBy=amount&descending=true");

        await user.click(await screen.findByRole("button", { name: "Експорт XLSX" }));

        await waitFor(() => expect(saved).toHaveLength(1));
        expect(calls[0]?.body).toEqual({ format: "Xlsx", state: "Active", sortBy: "amount", descending: true });
    });

    it("offers to drop the filters that leave nothing", async () => {
        const { calls, user } = renderRegister([], "/contracts?state=Terminated");

        const empty = (await screen.findByText("Договорів не знайдено")).parentElement as HTMLElement;
        await user.click(within(empty).getByRole("button", { name: "Скинути фільтри" }));
        await waitFor(() => expect(calls.at(-1)?.query.has("State")).toBe(false));
        expect(await screen.findByText("Договорів ще немає")).toBeInTheDocument();
    });

    it("says that a guest has no register", async () => {
        mockApi("get", "/api/v1/contracts", problem(403, "forbidden", "Недоступно."));
        renderPage(<ContractsPage />, { path: "/contracts" });

        expect(await screen.findByText("Реєстр договорів недоступний")).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Експорт XLSX" })).not.toBeInTheDocument();
    });
});
