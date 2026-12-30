import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it, onTestFinished, vi } from "vitest";
import { makePage, makeUserRef, type Schemas } from "@/test/factories";
import { exportAs, makeOrdered, orderedText } from "@/test/jobs";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { chooseOption } from "@/test/signing";
import { fileSha256, makeRound } from "@/features/documents/testing/acquaintance";
import { AcquaintanceSheetPage } from "./AcquaintanceSheetPage";

/**
 * The head of a sheet.
 * @param changes What differs.
 * @returns The sheet.
 */
function makeSheet(changes: Partial<Schemas["AcquaintanceSheetDto"]> = {}): Schemas["AcquaintanceSheetDto"] {
    return {
        registrationNumber: "2026/0001",
        title: "Правила внутрішнього розпорядку",
        completedAt: "2026-11-03T10:00:00Z",
        fileSha256,
        round: makeRound(),
        sources: ["Відділ кадрів"],
        units: [{ id: "unit-1", name: "Відділ кадрів", recipients: 204, acknowledged: 187 }],
        newEmployees: 0,
        remindedToday: false,
        ...changes,
    };
}

/**
 * A person of the round who has acknowledged the document.
 * @param changes What differs.
 * @returns The person.
 */
function makeEntry(changes: Partial<Schemas["AcquaintanceEntryDto"]> = {}): Schemas["AcquaintanceEntryDto"] {
    return {
        id: "entry-1",
        person: makeUserRef({ id: "user-2", fullName: "Коваленко Марія Андріївна" }),
        position: "Інженер",
        unit: "Відділ кадрів",
        state: "Acknowledged",
        acknowledgedAt: "2026-11-05T10:00:00Z",
        certificateSerialNumber: null,
        certificateIssuer: null,
        ...changes,
    };
}

/** Two people: one has acknowledged the document, one has not. */
const people = [
    makeEntry(),
    makeEntry({
        id: "entry-2",
        person: makeUserRef({ id: "user-3", fullName: "Бондар Олег Іванович" }),
        state: "Pending",
        acknowledgedAt: null,
    }),
];

/**
 * Renders the sheet of a round.
 * @param sheet The head.
 * @param entries The people.
 * @returns The page and the requests for the people.
 */
function show(sheet = makeSheet(), entries: Schemas["AcquaintanceEntryDto"][] = people) {
    const heads = mockApi("get", "/api/v1/documents/{id}/acquaintance/rounds/{roundId}", sheet);
    const lists = mockApi("get", "/api/v1/documents/{id}/acquaintance/rounds/{roundId}/entries", makePage(entries, { pageSize: 100 }));
    const page = renderPage(<AcquaintanceSheetPage />, {
        path: "/documents/:id/acquaintance/:roundId",
        url: "/documents/doc-1/acquaintance/round-1",
    });
    return { ...page, heads, lists };
}

describe("AcquaintanceSheetPage", () => {
    it("names the document and everybody who was asked", async () => {
        show();

        const row = (await screen.findByRole("cell", { name: "Коваленко Марія Андріївна" })).closest("tr") as HTMLElement;
        expect(within(row).getByText("Інженер")).toBeInTheDocument();
        expect(screen.getByText("Ще не ознайомлено")).toBeInTheDocument();
        expect(screen.getByText(fileSha256)).toBeInTheDocument();
        expect(screen.getAllByText("Ознайомилися 187 з 204").length).toBeGreaterThan(0);
        expect(screen.queryByRole("columnheader", { name: /^Сертифікат підпису/ })).not.toBeInTheDocument();
    });

    it("gives the certificate and the signed statement of a signed acknowledgement", async () => {
        show(makeSheet({ round: makeRound({ requiresSignature: true }) }), [
            makeEntry({ certificateSerialNumber: "58E2D9E7F900DD6E", certificateIssuer: "Тестовий надавач" }),
        ]);

        const link = await screen.findByRole("link", { name: "58E2D9E7F900DD6E" });
        expect(link.getAttribute("href")).toMatch(
            /\/api\/v1\/documents\/doc-1\/acquaintance\/rounds\/round-1\/entries\/entry-1\/signature$/,
        );
        expect(screen.getByText(/Він не є підписом самого документа/)).toBeInTheDocument();
    });

    it("reads every hundred of the people, shows ten of them and sorts them all", async () => {
        const all = Array.from({ length: 205 }, (_, index) =>
            makeEntry({
                id: `entry-${index}`,
                person: makeUserRef({ id: `user-${index}`, fullName: `Працівник ${String(index).padStart(3, "0")}` }),
            }),
        );
        mockApi("get", "/api/v1/documents/{id}/acquaintance/rounds/{roundId}", makeSheet());
        const lists = mockApi("get", "/api/v1/documents/{id}/acquaintance/rounds/{roundId}/entries", ({ query }) => {
            const page = Number(query.get("page"));
            return Response.json(makePage(all.slice((page - 1) * 100, page * 100), { page, pageSize: 100, totalCount: all.length }));
        });
        const { user } = renderPage(<AcquaintanceSheetPage />, {
            path: "/documents/:id/acquaintance/:roundId",
            url: "/documents/doc-1/acquaintance/round-1",
        });

        const table = await screen.findByRole("table", { name: "Працівники" });
        expect(within(table).getAllByRole("row")).toHaveLength(11);
        expect(lists.map((call) => call.query.get("page"))).toEqual(["1", "2", "3"]);
        expect(screen.getByText("Тут видно лише частину переліку. У PDF він є весь.")).toBeInTheDocument();

        await user.click(within(table).getByRole("button", { name: "Працівник" }));
        await user.click(within(table).getByRole("button", { name: "Працівник" }));
        expect(within(table).getAllByRole("row")[1]).toHaveTextContent("Працівник 204");
        await user.click(screen.getByRole("link", { name: "2" }));
        expect(await screen.findByRole("cell", { name: "Працівник 194" })).toBeInTheDocument();
        // The order is the page's own work: nothing was read again.
        expect(lists).toHaveLength(3);
    });

    it("filters by the state and exports what it shows", async () => {
        const exported = mockApi("post", "/api/v1/documents/{id}/acquaintance/rounds/{roundId}/exports", makeOrdered);
        const { user, lists } = show();
        await screen.findByRole("cell", { name: "Коваленко Марія Андріївна" });

        await chooseOption(user, "Статус", "Ще не ознайомилися");
        await waitFor(() => expect(lists.at(-1)?.query.get("state")).toBe("Pending"));
        await exportAs(user, "Excel");

        expect(await screen.findByText(orderedText)).toBeInTheDocument();
        expect(exported[0]?.body).toEqual({ format: "Xlsx", state: "Pending" });

        const sheets = mockApi("post", "/api/v1/documents/{id}/acquaintance/rounds/{roundId}/sheet.pdf", makeOrdered);
        await user.click(screen.getByRole("button", { name: "Підготувати PDF" }));
        await waitFor(() => expect(sheets).toHaveLength(1));
        expect(Object.fromEntries(sheets[0]?.query ?? [])).toEqual({ state: "Pending" });
    });

    it("prints the PDF of the round", async () => {
        const open = vi.spyOn(window, "open").mockReturnValue(null);
        onTestFinished(() => open.mockRestore());
        const { user } = show();

        await user.click(await screen.findByRole("button", { name: "Друкувати" }));

        expect(open).toHaveBeenCalledWith(
            "/api/v1/documents/doc-1/acquaintance/rounds/round-1/sheet.pdf?inline=true",
            "_blank",
            "noopener,noreferrer",
        );
    });

    it("prints only the people the filters of the page leave", async () => {
        const open = vi.spyOn(window, "open").mockReturnValue(null);
        onTestFinished(() => open.mockRestore());
        const { user } = show();

        await screen.findByRole("cell", { name: "Коваленко Марія Андріївна" });
        await chooseOption(user, "Статус", "Ще не ознайомилися");
        await user.click(screen.getByRole("button", { name: "Друкувати" }));

        expect(open).toHaveBeenCalledWith(
            "/api/v1/documents/doc-1/acquaintance/rounds/round-1/sheet.pdf?state=Pending&inline=true",
            "_blank",
            "noopener,noreferrer",
        );
    });

    it("reminds, and offers it again only the next day", async () => {
        const reminded = mockApi("post", "/api/v1/documents/{id}/acquaintance/rounds/{roundId}/reminders", 204);
        const { user } = show();
        const remind = await screen.findByRole("button", { name: "Нагадати тим, хто не ознайомився" });
        mockApi("get", "/api/v1/documents/{id}/acquaintance/rounds/{roundId}", makeSheet({ remindedToday: true }));
        await user.click(remind);

        expect(await screen.findByText("Сьогодні нагадування вже надіслано. Наступне можна надіслати завтра.")).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Нагадати тим, хто не ознайомився" })).toBeDisabled();
        expect(reminded).toHaveLength(1);
    });

    it("adds the new employees and closes the round after a question", async () => {
        const added = mockApi("post", "/api/v1/documents/{id}/acquaintance/rounds/{roundId}/recipients", 204);
        const closed = mockApi("post", "/api/v1/documents/{id}/acquaintance/rounds/{roundId}/closure", 204);
        const { user } = show(makeSheet({ newEmployees: 3 }));
        await user.click(await screen.findByRole("button", { name: "Додати нових працівників: 3" }));
        await waitFor(() => expect(added).toHaveLength(1));

        const close = screen.getByRole("button", { name: "Закрити ознайомлення" });
        await waitFor(() => expect(close).toBeEnabled());
        await user.click(close);
        const heading = await screen.findByRole("heading", { name: "Закрити ознайомлення?" });
        expect(closed).toHaveLength(0);
        await user.click(within(heading.closest("dialog") as HTMLElement).getByRole("button", { name: "Закрити ознайомлення" }));
        await waitFor(() => expect(closed).toHaveLength(1));
    });

    it("says that a sheet the person may not see is not there", async () => {
        mockApi("get", "/api/v1/documents/{id}/acquaintance/rounds/{roundId}", problem(404, "not_found"));
        renderPage(<AcquaintanceSheetPage />, {
            path: "/documents/:id/acquaintance/:roundId",
            url: "/documents/doc-1/acquaintance/round-1",
        });

        expect(await screen.findByText("Документ не знайдено")).toBeInTheDocument();
    });
});
