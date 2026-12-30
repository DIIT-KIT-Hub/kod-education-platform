import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makeUser, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { IntegrationsPage } from "@/features/integrations/pages/IntegrationsPage";

/** What a connection may give in the tests. */
const options: Schemas["ScimOptionsDto"] = {
    baseUrl: "https://odc.example.com/o/ORG/api/v1/scim/v2",
    units: [{ id: "00000000-0000-7000-8000-0000000000a1", name: "Відділ кадрів" }],
    roles: [{ id: "00000000-0000-7000-8000-0000000000a2", name: "Працівник" }],
    defaultLifetimeDays: 180,
    longestLifetimeDays: 365,
    maxPerOrganization: 5,
};

/**
 * A connection.
 * @param overrides Changed fields.
 * @returns The connection.
 */
function makeConnection(overrides: Partial<Schemas["ScimConnectionDto"]> = {}): Schemas["ScimConnectionDto"] {
    return {
        id: "s-1",
        name: "Entra ID",
        beginning: "odc_scim_0193",
        unitName: "Відділ кадрів",
        roleName: "Працівник",
        createdByName: "Коваль Ірина",
        createdAt: "2026-12-01T08:00:00Z",
        expiresAt: "2099-01-01T00:00:00Z",
        lastUsedAt: null,
        endedAt: null,
        ...overrides,
    };
}

/**
 * Renders the tab.
 * @param connections The connections.
 * @returns The page.
 */
function renderTab(...connections: Schemas["ScimConnectionDto"][]) {
    mockApi("get", "/api/v1/integrations/scim-connections", connections);
    mockApi("get", "/api/v1/integrations/scim-connections/options", options);
    return renderPage(<IntegrationsPage />, {
        path: "/integrations",
        url: "/integrations",
        user: makeUser({ permissions: ["users.manage"] }),
        state: { view: "tab=scim" },
    });
}

/**
 * The dialog with a heading.
 * @param name The heading.
 * @returns The dialog.
 */
async function dialogOf(name: string): Promise<HTMLElement> {
    return (await screen.findByRole("heading", { name })).closest("dialog") as HTMLElement;
}

describe("the provisioning connections", () => {
    it("shows ten at a time and sorts by a heading", async () => {
        const { user } = renderTab(
            ...Array.from({ length: 12 }, (_, index) =>
                makeConnection({ id: `s-${index + 1}`, name: `Система ${index + 1}`, unitName: `Відділ ${12 - index}` }),
            ),
        );

        const table = within(await screen.findByRole("table", { name: "З'єднання SCIM організації" }));
        expect(table.getAllByRole("row")).toHaveLength(11);
        expect(table.queryByText("Система 12")).not.toBeInTheDocument();

        await user.click(table.getByRole("button", { name: "Підрозділ" }));
        await waitFor(() => expect(table.getAllByRole("row")[1]).toHaveTextContent("Система 12"));
    });

    it("asks for the name, the unit and the role before anything is sent", async () => {
        const created = mockApi("post", "/api/v1/integrations/scim-connections", {});
        const { user } = renderTab();

        await user.click(await screen.findByRole("button", { name: "Створити з'єднання" }));
        const form = await dialogOf("Нове з'єднання SCIM");
        await user.click(within(form).getByRole("button", { name: "Створити з'єднання" }));

        expect(await within(form).findByText("Назвіть з'єднання, щоб потім упізнати його в списку.")).toBeInTheDocument();
        expect(within(form).getByText("Оберіть підрозділ.")).toBeInTheDocument();
        expect(within(form).getByText("Оберіть роль.")).toBeInTheDocument();
        expect(created).toHaveLength(0);
    });

    it("renews a token after a question and shows it once with the address", async () => {
        const renewed = mockApi("post", "/api/v1/integrations/scim-connections/{id}/token", {
            id: "s-1",
            token: "odc_scim_new_secret",
            baseUrl: options.baseUrl,
            expiresAt: "2027-06-24T00:00:00Z",
        });
        const { user } = renderTab(makeConnection());

        await user.click(await screen.findByRole("button", { name: "Видати новий токен для «Entra ID»" }));
        const question = await dialogOf("Видати новий токен для «Entra ID»?");
        await user.click(within(question).getByRole("button", { name: "Видати новий токен" }));

        const secret = await dialogOf("Токен створено");
        expect(within(secret).getByText("odc_scim_new_secret")).toBeInTheDocument();
        expect(within(secret).getByText(options.baseUrl)).toBeInTheDocument();
        expect(renewed[0]?.body).toEqual({ lifetimeDays: 180 });

        await user.click(within(secret).getByRole("button", { name: "Закрити, усе збережено" }));
        await waitFor(() => expect(screen.queryByText("odc_scim_new_secret")).not.toBeInTheDocument());
    });

    it("revokes a connection after a question and offers nothing for a revoked one", async () => {
        const revoked = mockApi("delete", "/api/v1/integrations/scim-connections/{id}", 204);
        const { user } = renderTab(makeConnection(), makeConnection({ id: "s-2", name: "Стара", endedAt: "2026-12-05T08:00:00Z" }));

        expect(await screen.findAllByRole("button", { name: /^Відкликати з'єднання/ })).toHaveLength(1);
        await user.click(screen.getByRole("button", { name: "Відкликати з'єднання «Entra ID»" }));
        const question = await dialogOf("Відкликати з'єднання «Entra ID»?");
        await user.click(within(question).getByRole("button", { name: "Відкликати з'єднання" }));

        await waitFor(() => expect(revoked[0]?.path).toBe("/api/v1/integrations/scim-connections/s-1"));
    });

    it("says that a token expired", async () => {
        renderTab(makeConnection({ expiresAt: "2026-01-01T00:00:00Z" }));

        expect(await screen.findByText("Строк дії токена минув")).toBeInTheDocument();
    });

    it("shows why a token was not renewed and a connection not revoked", async () => {
        mockApi("post", "/api/v1/integrations/scim-connections/{id}/token", () => problem(409, "conflict", "З'єднання вже відкликано."));
        mockApi("delete", "/api/v1/integrations/scim-connections/{id}", () => problem(404, "not_found", "З'єднання не знайдено."));
        const { user } = renderTab(makeConnection());

        await user.click(await screen.findByRole("button", { name: "Видати новий токен для «Entra ID»" }));
        const renewal = await dialogOf("Видати новий токен для «Entra ID»?");
        await user.click(within(renewal).getByRole("button", { name: "Видати новий токен" }));
        expect(await screen.findByText("З'єднання вже відкликано.")).toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: "Відкликати з'єднання «Entra ID»" }));
        const question = await dialogOf("Відкликати з'єднання «Entra ID»?");
        await user.click(within(question).getByRole("button", { name: "Відкликати з'єднання" }));
        expect(await screen.findByText("З'єднання не знайдено.")).toBeInTheDocument();
    });
});
