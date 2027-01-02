import { screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it } from "vitest";
import { Permissions } from "@/shared/session/session";
import { makePage, makeUser } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { dealId, makeDealRow } from "@/features/deals/testing/helpers";
import { DealsPage } from "./DealsPage";

/**
 * Renders the register.
 * @param url The address with the view.
 * @param permissions The permissions of the user (every one by default).
 * @returns The rendered page.
 */
function renderDeals(url = "/deals", permissions?: string[]) {
    return renderPage(<DealsPage />, { path: "/deals", url, ...(permissions ? { user: makeUser({ permissions }) } : {}) });
}

beforeEach(() => {
    mockApi("get", "/api/v1/deal-rooms/everywhere", []);
});

describe("DealsPage", () => {
    it("shows the open deals with the person's role and opens one by its row", async () => {
        const calls = mockApi("get", "/api/v1/deal-rooms", makePage([makeDealRow()]));
        const { user } = renderDeals();

        const row = (await screen.findByRole("link", { name: "Постачання обладнання" })).closest("tr") as HTMLElement;
        expect(within(row).getByText("Ведучий")).toBeInTheDocument();
        expect(within(row).getByText("ТОВ «Обрій»")).toBeInTheDocument();
        expect(calls[0]?.query.get("State")).toBe("Open");

        await user.click(within(row).getByText("Ведучий"));
        expect(await navigatedTo()).toBe(`/deals/${dealId}`);
    });

    it("asks for the deals of another state", async () => {
        const calls = mockApi("get", "/api/v1/deal-rooms", makePage([makeDealRow()]));
        const { user } = renderDeals();
        await screen.findByRole("link", { name: "Постачання обладнання" });

        await user.click(screen.getByRole("combobox", { name: "Статус угоди" }));
        await user.click(await screen.findByRole("option", { name: "Усі статуси" }));
        await waitFor(() => expect(calls.at(-1)?.query.has("State")).toBe(false));
    });

    it("lets only whoever manages deals create one", async () => {
        mockApi("get", "/api/v1/deal-rooms", makePage([]));
        renderDeals("/deals", []);

        expect(await screen.findByText("Відкритих угод немає")).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Нова угода" })).not.toBeInTheDocument();
        expect(screen.queryByRole("combobox", { name: "Чиї угоди" })).not.toBeInTheDocument();
    });

    it("creates a deal and opens it", async () => {
        mockApi("get", "/api/v1/deal-rooms", makePage([]));
        const created = mockApi("post", "/api/v1/deal-rooms", { id: "deal-2" });
        const { user } = renderDeals("/deals", [Permissions.dealsManage]);

        await user.click(await screen.findByRole("button", { name: "Нова угода" }));
        const dialog = within(await screen.findByRole("dialog"));
        await user.click(dialog.getByRole("button", { name: "Створити угоду" }));
        expect(await dialog.findByText("Вкажіть назву угоди.")).toBeInTheDocument();
        expect(created).toHaveLength(0);

        await user.type(dialog.getByRole("textbox", { name: /Назва угоди/ }), "Оренда складу");
        await user.click(dialog.getByRole("button", { name: "Створити угоду" }));
        expect(await navigatedTo()).toBe("/deals/deal-2");
        expect(created[0]?.body).toEqual({ name: "Оренда складу", description: null, counterpartyIds: [], organizationUnitId: null });
    });

    it("lists the deals of other organizations under the register", async () => {
        mockApi("get", "/api/v1/deal-rooms", makePage([]));
        mockApi("get", "/api/v1/deal-rooms/everywhere", [
            {
                id: "deal-9",
                name: "Спільний проєкт",
                state: "Open",
                myRole: "Member",
                memberCount: 2,
                activeAt: "2026-12-20T09:00:00Z",
                organizationId: "00000000-0000-7000-8000-0000000000f9",
                organizationCode: "FUND",
                organizationName: "Фонд",
            },
        ]);
        renderDeals("/deals", []);

        expect(await screen.findByRole("heading", { name: "Угоди в інших організаціях" })).toBeInTheDocument();
        expect(screen.getByRole("link", { name: /Спільний проєкт/ })).toHaveAttribute("href", expect.stringContaining("/deals/deal-9"));
    });
});
