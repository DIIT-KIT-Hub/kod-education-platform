import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makePage, makeUser, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { IntegrationsPage } from "./IntegrationsPage";

/** What a key may be given in the tests. */
const options: Schemas["ApiKeyOptionsDto"] = {
    scopes: [
        { code: "documents.view", title: "Перегляд документів", description: "Документи, які Ви бачите." },
        { code: "documents.create", title: "Створення документів", description: "Нові документи." },
    ],
    defaultLifetimeDays: 90,
    longestLifetimeDays: 365,
    maxPerPerson: 10,
    canCreate: true,
};

/**
 * An API key.
 * @param overrides Changed fields.
 * @returns The key.
 */
function makeKey(overrides: Partial<Schemas["ApiKeyDto"]> = {}): Schemas["ApiKeyDto"] {
    return {
        id: "k-1",
        name: "Облікова програма",
        beginning: "odc_pat_0193",
        ownerId: "u-1",
        ownerName: "Коваль Ірина",
        organizationCode: "ORG",
        organizationName: "Організація",
        scopes: options.scopes.slice(0, 1),
        createdAt: "2026-12-01T08:00:00Z",
        expiresAt: "2099-01-01T00:00:00Z",
        lastUsedAt: null,
        lastUsedAddress: null,
        endedAt: null,
        endReason: null,
        ...overrides,
    };
}

/**
 * A webhook.
 * @param overrides Changed fields.
 * @returns The webhook.
 */
function makeWebhook(overrides: Partial<Schemas["WebhookDto"]> = {}): Schemas["WebhookDto"] {
    return {
        id: "w-1",
        name: "Облік",
        url: "https://hooks.example.com/odc",
        events: ["document.signed"],
        isActive: true,
        consecutiveFailures: 0,
        disabledAt: null,
        disabledReason: null,
        createdAt: "2026-12-01T08:00:00Z",
        createdByName: "Коваль Ірина",
        revision: "1",
        ...overrides,
    };
}

/**
 * Renders the page for a person with these permissions.
 * @param permissions The permissions.
 * @param tab The open tab.
 * @returns The page.
 */
function renderFor(permissions: readonly string[], tab = "") {
    return renderPage(<IntegrationsPage />, {
        path: "/integrations",
        url: "/integrations",
        user: makeUser({ permissions: [...permissions] }),
        state: { view: tab ? `tab=${tab}` : "" },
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

describe("the API keys", () => {
    /**
     * Renders the person's own keys.
     * @param keys The keys.
     * @param offered What a key may be given.
     * @returns The page.
     */
    function renderKeys(keys: Schemas["ApiKeyDto"][], offered = options) {
        mockApi("get", "/api/v1/integrations/api-keys", keys);
        mockApi("get", "/api/v1/integrations/api-keys/options", offered);
        return renderFor(["integrations.use"]);
    }

    it("creates a key after the checks and shows it once", async () => {
        const created = mockApi("post", "/api/v1/integrations/api-keys", {
            id: "k-2",
            token: "odc_pat_new_secret",
            expiresAt: "2027-03-24T00:00:00Z",
        });
        const { user } = renderKeys([]);

        await user.click(await screen.findByRole("button", { name: "Створити ключ" }));
        const form = await dialogOf("Новий ключ API");
        await user.click(within(form).getByRole("button", { name: "Створити ключ" }));
        expect(await within(form).findByText("Назвіть ключ API, щоб потім упізнати його в списку.")).toBeInTheDocument();
        expect(within(form).getByText("Оберіть хоча б один дозвіл.")).toBeInTheDocument();

        await user.type(within(form).getByLabelText(/Назва ключа/), "1С");
        await user.click(within(form).getByLabelText(/Створення документів/));
        expect(await within(form).findByText(/лише разом із переглядом/)).toBeInTheDocument();
        await user.click(within(form).getByLabelText(/Перегляд документів/));
        await user.click(within(form).getByRole("button", { name: "Створити ключ" }));

        const secret = await dialogOf("Ключ створено");
        expect(within(secret).getByText("odc_pat_new_secret")).toBeInTheDocument();
        expect(within(secret).queryByText(/mcpServers/)).not.toBeInTheDocument();
        expect(created).toHaveLength(1);
        expect(created[0]?.body).toMatchObject({ name: "1С", lifetimeDays: 90 });
        expect(created[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");

        await user.click(within(secret).getByRole("button", { name: "Закрити, усе збережено" }));
        await waitFor(() => expect(screen.queryByText("odc_pat_new_secret")).not.toBeInTheDocument());
    });

    it("shows the settings of an AI assistant only with a key that may read through MCP", async () => {
        const created = mockApi("post", "/api/v1/integrations/api-keys", {
            id: "k-4",
            token: "odc_pat_assistant",
            expiresAt: "2027-03-24T00:00:00Z",
        });
        const mcp = { code: "mcp.read", title: "Читання через MCP (для ШІ-асистентів)", description: "Лише читання." };
        const { user } = renderKeys([], { ...options, scopes: [...options.scopes, mcp] });

        await user.click(await screen.findByRole("button", { name: "Створити ключ" }));
        const form = await dialogOf("Новий ключ API");
        await user.type(within(form).getByLabelText(/Назва ключа/), "Асистент");
        await user.click(within(form).getByLabelText(/Читання через MCP/));
        await user.click(within(form).getByRole("button", { name: "Створити ключ" }));
        expect(await within(form).findByText(/лише разом із переглядом/)).toBeInTheDocument();
        await user.click(within(form).getByLabelText(/Перегляд документів/));
        await user.click(within(form).getByRole("button", { name: "Створити ключ" }));

        const secret = await dialogOf("Ключ створено");
        expect(within(secret).getByRole("heading", { name: "Налаштування для ШІ-асистента" })).toBeInTheDocument();
        expect(within(secret).getByText(/"Authorization": "Bearer odc_pat_assistant"/)).toBeInTheDocument();
        expect(within(secret).getByRole("button", { name: "Скопіювати налаштування" })).toBeInTheDocument();
        expect(created[0]?.body).toMatchObject({ scopes: expect.arrayContaining(["documents.view", "mcp.read"]) });
    });

    it("shows ten keys at a time and sorts the whole list by a heading", async () => {
        const keys = Array.from({ length: 12 }, (_, index) => makeKey({ id: `k-${index + 1}`, name: `Програма ${index + 1}` }));
        const { user } = renderKeys(keys);

        const table = within(await screen.findByRole("table", { name: "Мої ключі API" }));
        expect(table.getAllByRole("row")).toHaveLength(11);
        await user.click(screen.getByRole("link", { name: "Наступна сторінка" }));
        expect(await table.findByText("Програма 12")).toBeInTheDocument();
        expect(table.getAllByRole("row")).toHaveLength(3);

        // Another order starts from the first page; a second press turns it round, and digits count by their value.
        await user.click(table.getByRole("button", { name: "Ключ" }));
        await waitFor(() => expect(table.getAllByRole("row")[1]).toHaveTextContent("Програма 1"));
        await user.click(table.getByRole("button", { name: "Ключ" }));
        await waitFor(() => expect(table.getAllByRole("row")[1]).toHaveTextContent("Програма 12"));
    });

    it("says why a key ended and offers to revoke only one in force", async () => {
        renderKeys([makeKey(), makeKey({ id: "k-3", name: "Стара", endedAt: "2026-12-05T08:00:00Z", endReason: "AccountChanged" })]);

        expect(await screen.findByText("Чинний")).toBeInTheDocument();
        expect(screen.getByText("Зупинено через зміну доступу до облікового запису")).toBeInTheDocument();
        expect(screen.getAllByRole("button", { name: /^Відкликати ключ/ })).toHaveLength(1);
    });

    it("revokes a key after a question", async () => {
        const revoked = mockApi("delete", "/api/v1/integrations/api-keys/{id}", 204);
        const { user } = renderKeys([makeKey()]);

        await user.click(await screen.findByRole("button", { name: "Відкликати ключ «Облікова програма»" }));
        const question = await dialogOf("Відкликати ключ «Облікова програма»?");
        await user.click(within(question).getByRole("button", { name: "Відкликати ключ" }));

        expect(await screen.findByText("Ключ відкликано")).toBeInTheDocument();
        expect(revoked[0]?.path).toBe("/api/v1/integrations/api-keys/k-1");
    });

    it("offers no new key where the person does not work", async () => {
        renderKeys([], { ...options, canCreate: false });

        expect(await screen.findByText("Створити ключ можна лише в організації, де Ви працюєте.")).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Створити ключ" })).not.toBeInTheDocument();
    });

    it("lets whoever manages the accounts revoke the keys of the organization's people", async () => {
        mockApi("get", "/api/v1/integrations/api-keys/all", [makeKey()]);
        const revoked = mockApi("delete", "/api/v1/integrations/api-keys/all/{id}", 204);
        mockApi("get", "/api/v1/integrations/webhooks", []);
        const { user } = renderFor(["integrations.manage", "users.manage"]);

        await user.click(await screen.findByRole("link", { name: "Ключі працівників" }));
        expect(await screen.findByText("Коваль Ірина")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Відкликати ключ «Облікова програма»" }));
        const question = await dialogOf("Відкликати ключ «Облікова програма»?");
        await user.click(within(question).getByRole("button", { name: "Відкликати ключ" }));

        await waitFor(() => expect(revoked).toHaveLength(1));
    });
});

describe("the webhooks", () => {
    /**
     * Renders the webhooks.
     * @param webhooks The webhooks.
     * @returns The page.
     */
    function renderWebhooks(...webhooks: Schemas["WebhookDto"][]) {
        mockApi("get", "/api/v1/integrations/webhooks", webhooks);
        return renderFor(["integrations.manage"]);
    }

    it("creates a webhook only for a right address and shows its secret", async () => {
        const created = mockApi("post", "/api/v1/integrations/webhooks", { id: "w-2", secret: "odc_whsec_new" });
        const { user } = renderWebhooks();

        await user.click(await screen.findByRole("button", { name: "Створити вебхук" }));
        const form = await dialogOf("Новий вебхук");
        await user.type(within(form).getByLabelText(/^Назва/), "Облік");
        await user.type(within(form).getByLabelText(/^Адреса/), "http://10.0.0.1/");
        await user.click(within(form).getByLabelText(/Підписант підписав документ/));
        expect(await within(form).findByText(/починається з https/)).toBeInTheDocument();

        await user.clear(within(form).getByLabelText(/^Адреса/));
        await user.type(within(form).getByLabelText(/^Адреса/), "https://hooks.example.com/odc");
        await user.click(within(form).getByRole("button", { name: "Створити вебхук" }));

        expect(await screen.findByText("odc_whsec_new")).toBeInTheDocument();
        expect(created[0]?.body).toEqual({
            name: "Облік",
            url: "https://hooks.example.com/odc",
            events: ["document.signed"],
            isActive: true,
        });
    });

    it("says why the cabinet switched a webhook off and tests only one that is on", async () => {
        renderWebhooks(makeWebhook({ isActive: false, disabledAt: "2026-12-05T08:00:00Z", disabledReason: "Gone" }));

        expect(await screen.findByText("Вимкнено")).toBeInTheDocument();
        expect(screen.getByText(/код 410/)).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Перевірити" })).toBeDisabled();
    });

    it("shows the log of deliveries and sends one again", async () => {
        const delivery: Schemas["WebhookDeliveryDto"] = {
            id: "d-1",
            eventType: "document.signed",
            status: "Dead",
            attempts: 10,
            nextAttemptAt: null,
            lastAttemptAt: "2026-12-05T08:00:00Z",
            lastStatusCode: 500,
            lastFailure: "Status",
            createdAt: "2026-12-04T08:00:00Z",
            finishedAt: "2026-12-05T08:00:00Z",
        };
        const listed = mockApi("get", "/api/v1/integrations/webhooks/{id}/deliveries", makePage([delivery]));
        const retried = mockApi("post", "/api/v1/integrations/webhooks/{id}/deliveries/{deliveryId}/retry", 204);
        const { user } = renderWebhooks(makeWebhook());

        await user.click(await screen.findByRole("button", { name: "Журнал доставки" }));
        expect(await screen.findByText("Не доставлено")).toBeInTheDocument();
        expect(screen.getByText("Сервер не прийняв подію")).toBeInTheDocument();
        expect(screen.getByText("500")).toBeInTheDocument();
        expect(listed[0]?.query.get("PageSize")).toBe("10");
        expect(listed[0]?.query.has("SortBy")).toBe(false);
        await user.click(screen.getByRole("button", { name: "Статус" }));
        await waitFor(() => expect(listed.at(-1)?.query.get("SortBy")).toBe("status"));
        await user.click(screen.getByRole("button", { name: "Надіслати ще раз" }));

        expect(await screen.findByText("Подію поставлено в чергу")).toBeInTheDocument();
        expect(retried[0]?.path).toBe("/api/v1/integrations/webhooks/w-1/deliveries/d-1/retry");
    });

    it("shows the server's refusal of a new secret", async () => {
        mockApi("post", "/api/v1/integrations/webhooks/{id}/secret", problem(409, "concurrency", "Вебхук змінили."));
        const { user } = renderWebhooks(makeWebhook());

        await user.click(await screen.findByRole("button", { name: "Змінити секрет вебхука «Облік»" }));
        const question = await dialogOf("Змінити секрет вебхука «Облік»?");
        await user.click(within(question).getByRole("button", { name: "Змінити секрет" }));

        expect(await screen.findByText("Вебхук змінили.")).toBeInTheDocument();
    });

    it("changes a webhook with the revision its form was opened with", async () => {
        const updated = mockApi("put", "/api/v1/integrations/webhooks/{id}", 204);
        const { user } = renderWebhooks(makeWebhook({ consecutiveFailures: 3 }));

        expect(await screen.findByText("Невдалих спроб поспіль: 3")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Змінити вебхук «Облік»" }));
        const form = await dialogOf("Змінити вебхук");
        const name = within(form).getByLabelText(/^Назва/);
        await user.clear(name);
        await user.type(name, "Бухгалтерія");
        await user.click(within(form).getByRole("checkbox", { name: /^Увімкнено/ }));
        await user.click(within(form).getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Вебхук збережено")).toBeInTheDocument();
        expect(updated[0]?.body).toMatchObject({ name: "Бухгалтерія", isActive: false, revision: "1" });
        await waitFor(() => expect(screen.queryByRole("dialog", { name: "Змінити вебхук" })).not.toBeInTheDocument());
    });

    it("keeps the form when the server refuses the change", async () => {
        mockApi("put", "/api/v1/integrations/webhooks/{id}", problem(400, "webhook_address", "Ця адреса не підходить."));
        const { user } = renderWebhooks(makeWebhook());

        await user.click(await screen.findByRole("button", { name: "Змінити вебхук «Облік»" }));
        const form = await dialogOf("Змінити вебхук");
        await user.type(within(form).getByLabelText(/^Назва/), " 2");
        await user.click(within(form).getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Ця адреса не підходить.")).toBeInTheDocument();
        expect(within(form).getByLabelText(/^Назва/)).toHaveValue("Облік 2");
        await user.click(within(form).getByRole("button", { name: "Скасувати" }));
    });

    it("sends a trial event and opens the log to see it", async () => {
        const tested = mockApi("post", "/api/v1/integrations/webhooks/{id}/test", 204);
        mockApi("get", "/api/v1/integrations/webhooks/{id}/deliveries", makePage([]));
        const { user } = renderWebhooks(makeWebhook());

        await user.click(await screen.findByRole("button", { name: "Перевірити" }));

        expect(await screen.findByText("Перевірку надіслано")).toBeInTheDocument();
        expect(tested[0]?.path).toBe("/api/v1/integrations/webhooks/w-1/test");
        const log = await screen.findByRole("dialog", { name: /Журнал доставки/ });
        await user.click(within(log).getAllByRole("button", { name: "Закрити" })[0] as HTMLElement);
        await waitFor(() => expect(screen.queryByRole("dialog", { name: /Журнал доставки/ })).not.toBeInTheDocument());
    });

    it("says why a trial event was not sent", async () => {
        mockApi("post", "/api/v1/integrations/webhooks/{id}/test", problem(429, "too_many_requests", "Забагато перевірок."));
        const { user } = renderWebhooks(makeWebhook());

        await user.click(await screen.findByRole("button", { name: "Перевірити" }));

        expect(await screen.findByText("Забагато перевірок.")).toBeInTheDocument();
    });

    it("shows a new secret once", async () => {
        mockApi("post", "/api/v1/integrations/webhooks/{id}/secret", { secret: "odc_whsec_second" });
        const { user } = renderWebhooks(makeWebhook());

        await user.click(await screen.findByRole("button", { name: "Змінити секрет вебхука «Облік»" }));
        const question = await dialogOf("Змінити секрет вебхука «Облік»?");
        await user.click(within(question).getByRole("button", { name: "Змінити секрет" }));

        const secret = await dialogOf("Секрет вебхука");
        expect(within(secret).getByText("odc_whsec_second")).toBeInTheDocument();
        await user.click(within(secret).getByRole("button", { name: "Закрити, усе збережено" }));
        await waitFor(() => expect(screen.queryByText("odc_whsec_second")).not.toBeInTheDocument());
    });

    it("deletes a webhook only after a question", async () => {
        const removed = mockApi("delete", "/api/v1/integrations/webhooks/{id}", 204);
        const { user } = renderWebhooks(makeWebhook());

        await user.click(await screen.findByRole("button", { name: "Видалити вебхук «Облік»" }));
        await user.click(within(await dialogOf("Видалити вебхук «Облік»?")).getByRole("button", { name: "Скасувати" }));
        expect(removed).toHaveLength(0);
        await user.click(screen.getByRole("button", { name: "Видалити вебхук «Облік»" }));
        await user.click(within(await dialogOf("Видалити вебхук «Облік»?")).getByRole("button", { name: "Видалити вебхук" }));

        expect(await screen.findByText("Вебхук видалено")).toBeInTheDocument();
        expect(removed[0]?.path).toBe("/api/v1/integrations/webhooks/w-1");
    });
});
