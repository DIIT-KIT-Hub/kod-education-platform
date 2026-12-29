import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { clearToastsAfterEach, findToast, makeAuditEntry } from "@/features/admin/testing/helpers";
import { AuditEventPage } from "./AuditEventPage";

clearToastsAfterEach();

/**
 * Shows the page of an event the server knows.
 * @param overrides The fields of the entry to change.
 * @returns The page and the recorded requests.
 */
function renderEvent(overrides: Partial<Schemas["AuditEntryDto"]> = {}) {
    const calls = mockApi("get", "/api/v1/audit-entries/{trail}/{id}", makeAuditEntry(overrides));
    return { ...renderPage(<AuditEventPage />, { path: "/admin/audit/:trail/:id", url: "/admin/audit/ORG/e-1" }), calls };
}

describe("AuditEventPage", () => {
    it("reads the event of the address once and tells who did it, when and from where", async () => {
        const { calls } = renderEvent({
            organizationCode: "ORG",
            entityType: "UnitType",
            entityId: "u-1",
            traceId: "0af7651916cd43dd8448eb211c80319c",
            userAgent: "Firefox/140",
            person: { id: "u-1", fullName: "Коваленко Марія", photoId: null, workplace: "Директор, Дирекція · Академія" },
        });

        expect(await screen.findByRole("heading", { level: 1, name: "Вхід до кабінету" })).toBeInTheDocument();
        expect(calls.map((call) => call.path)).toEqual(["/api/v1/audit-entries/ORG/e-1"]);
        const facts = screen.getByRole("heading", { name: "Про подію" }).closest("section, article, div:has(dl)") as HTMLElement;
        for (const text of [
            "Коваленко Марія Андріївна",
            "Директор, Дирекція · Академія",
            "10.0.0.7",
            "Firefox/140",
            "Chrome, Windows",
            "Тип підрозділу",
            "u-1",
            "0af7651916cd43dd8448eb211c80319c",
            "auth.sign-in",
        ]) {
            expect(within(facts).getByText(text)).toBeInTheDocument();
        }

        expect(screen.getByRole("link", { name: "Усі події запиту" })).toHaveAttribute("href", "/admin/audit");
        expect(screen.getByText("Подія нічого не змінила в даних кабінету.")).toBeInTheDocument();
    });

    it("names the server's own work and leaves out what the entry does not hold", async () => {
        renderEvent({ action: "data.changed", userName: null, ipAddress: null, details: "SaveSomething" });

        expect(await screen.findByText("Система")).toBeInTheDocument();
        expect(screen.getByText("Команда сервера")).toBeInTheDocument();
        expect(screen.getByText("SaveSomething")).toBeInTheDocument();
        expect(screen.queryByText("IP-адреса")).not.toBeInTheDocument();
        expect(screen.queryByText("Код запиту")).not.toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "Усі події запиту" })).not.toBeInTheDocument();
    });

    it("shows what the action changed: the changed properties first, the others on request", async () => {
        const { user } = renderEvent({
            changes: [
                {
                    entity: "UnitType",
                    key: "u-1",
                    state: "Modified",
                    before: { Name: "Відділ", Code: "DEPT", Description: null },
                    after: { Name: "Управління", Code: "DEPT", Description: "Опис" },
                    changed: ["Description", "Name"],
                    person: null,
                },
                {
                    entity: "OrganizationUnit",
                    key: "o-1",
                    state: "Added",
                    before: null,
                    after: { Name: "Кадри" },
                    changed: null,
                    person: null,
                },
                {
                    entity: "User",
                    key: "u-1",
                    state: "Modified",
                    before: { "Certificate.SerialNumber": "1", UpdatedAt: "2026-12-29T11:18:31.1056978+00:00", Unknown: "x" },
                    after: { "Certificate.SerialNumber": "1", UpdatedAt: "не дата", Unknown: "x" },
                    changed: ["UpdatedAt"],
                    person: { id: "u-1", fullName: "Адміністратор Системний", photoId: null, workplace: "Адміністратор, Дирекція" },
                },
                { entity: "…", key: null, state: "Truncated", before: null, after: null, changed: null, person: null },
            ],
        });

        const unitType = await screen.findByRole("region", { name: "Тип підрозділу u-1" });
        expect(within(unitType).getByText("Змінено")).toBeInTheDocument();
        const name = within(unitType)
            .getByRole("cell", { name: /^Назва/ })
            .closest("tr") as HTMLElement;
        expect(within(name).getByText("Відділ")).toBeInTheDocument();
        expect(within(name).getByText("Управління")).toBeInTheDocument();
        expect(within(name).getByText("(змінено)", { exact: false })).toBeInTheDocument();
        expect(within(unitType).getByText("null")).toBeInTheDocument();
        expect(within(unitType).queryByRole("cell", { name: "Код" })).not.toBeInTheDocument();

        await user.click(within(unitType).getByRole("button", { name: "Показати всі поля (+1)" }));
        const code = within(unitType).getByRole("cell", { name: "Код" }).closest("tr") as HTMLElement;
        expect(within(code).queryByText("(змінено)", { exact: false })).not.toBeInTheDocument();
        const rows = within(unitType)
            .getAllByRole("cell")
            .filter((cell) => cell.dataset.primary)
            .map((cell) => cell.textContent);
        expect(rows).toEqual([expect.stringMatching(/^Назва/), expect.stringMatching(/^Опис/), "Код"]);
        await user.click(within(unitType).getByRole("button", { name: "Лише змінені поля" }));
        expect(within(unitType).queryByRole("cell", { name: "Код" })).not.toBeInTheDocument();

        // A new entity has nothing to hide: every property stands there.
        const added = screen.getByRole("region", { name: "Підрозділ o-1" });
        expect(within(added).getByText("Додано")).toBeInTheDocument();
        expect(within(added).getByText("—")).toBeInTheDocument();
        expect(within(added).queryByRole("button", { name: /Показати всі поля/ })).not.toBeInTheDocument();

        // An account stands with its person, never as "User" and an identifier.
        const account = screen.getByRole("region", { name: "Обліковий запис Адміністратор Системний" });
        expect(within(account).getByText("Адміністратор, Дирекція")).toBeInTheDocument();
        expect(within(account).queryByText("u-1")).not.toBeInTheDocument();
        await user.click(within(account).getByRole("button", { name: "Показати всі поля (+2)" }));
        expect(within(account).getByRole("cell", { name: /^Час зміни/ })).toBeInTheDocument();
        expect(within(account).getByText("29.12.2026, 13:18:31,105")).toBeInTheDocument();
        expect(within(account).getByText("не дата")).toBeInTheDocument();
        expect(within(account).getByRole("cell", { name: "Сертифікат: Серійний номер" })).toBeInTheDocument();
        expect(within(account).getByRole("cell", { name: "Unknown" })).toBeInTheDocument();
        expect(screen.getByText("Решту змін не записано: запис завеликий.")).toBeInTheDocument();
    });

    it("pages many changes by ten and the fields of an entity by twenty-five, and sorts the fields", async () => {
        const fields = Object.fromEntries(Array.from({ length: 27 }, (_, index) => [`F${String(index + 1).padStart(2, "0")}`, "x"]));
        const change = { state: "Added", before: null, changed: null, person: null } as const;
        const { user } = renderEvent({
            changes: Array.from({ length: 11 }, (_, index) => ({
                ...change,
                entity: "UnitType",
                key: `k-${index + 1}`,
                after: index === 0 ? fields : { F01: "x" },
            })),
        });

        const first = await screen.findByRole("region", { name: "Тип підрозділу k-1" });
        expect(within(first).queryByRole("cell", { name: "F26" })).not.toBeInTheDocument();
        await user.click(within(first).getByRole("button", { name: "Поле" }));
        await user.click(within(first).getByRole("button", { name: "Поле" }));
        expect(within(first).getByRole("cell", { name: "F27" })).toBeInTheDocument();
        expect(within(first).queryByRole("cell", { name: "F01" })).not.toBeInTheDocument();

        expect(screen.queryByRole("region", { name: "Тип підрозділу k-11" })).not.toBeInTheDocument();
        await user.click(screen.getAllByRole("button", { name: "Наступна сторінка" }).at(-1) as HTMLElement);
        expect(screen.getByRole("region", { name: "Тип підрозділу k-11" })).toBeInTheDocument();
    });

    it("says that an event is not there and leads back to the log", async () => {
        mockApi("get", "/api/v1/audit-entries/{trail}/{id}", () => problem(404, "not_found", "Не знайдено."));
        renderPage(<AuditEventPage />, { path: "/admin/audit/:trail/:id", url: "/admin/audit/platform/e-9" });

        expect(await screen.findByText("Подію не знайдено")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До журналу" })).toHaveAttribute("href", "/admin/audit");
    });

    it("tells why an event could not be loaded without calling it missing", async () => {
        mockApi("get", "/api/v1/audit-entries/{trail}/{id}", () =>
            problem(503, "organization_unavailable", "База організації зараз не відповідає."),
        );
        renderPage(<AuditEventPage />, { path: "/admin/audit/:trail/:id", url: "/admin/audit/ORG/e-9" });

        expect(await findToast(/База організації зараз не відповідає/)).toBeInTheDocument();
        await waitFor(() => expect(screen.queryByText("Подію не знайдено")).not.toBeInTheDocument());
    });
});
