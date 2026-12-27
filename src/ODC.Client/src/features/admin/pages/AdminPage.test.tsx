import { screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { navigatedTo, renderPage } from "@/test/render";
import { userWith } from "@/features/admin/testing/helpers";
import { AdminPage } from "./AdminPage";

/** Every section of the hub with its address, in the order of the page. */
const allSections = [
    ["Користувачі", "/admin/users"],
    ["Ролі та дозволи", "/admin/roles"],
    ["Організації", "/admin/organizations"],
    ["Провайдери входу", "/admin/sign-in-providers"],
    ["Резервні копії", "/admin/backups"],
    ["Обслуговування", "/admin/maintenance"],
    ["Організації та підрозділи", "/admin/units"],
    ["Типи підрозділів", "/admin/unit-types"],
    ["Види документів", "/admin/document-types"],
    ["Журнали реєстрації", "/admin/registration-journals"],
    ["Теми звернень", "/admin/appeal-topics"],
    ["Неробочі дні", "/admin/non-working-days"],
    ["Новини", "/news/manage"],
    ["Звернення до підтримки", "/admin/requests"],
    ["Журнал аудиту", "/admin/audit"],
] as const;

/**
 * The titles of the section links shown on the page.
 * @returns The titles in order.
 */
function shownSections(): string[] {
    return screen
        .queryAllByRole("link")
        .filter((link) => link.closest("nav") === null)
        .map((link) => link.querySelector("span:nth-child(2)")?.textContent ?? "");
}

describe("AdminPage", () => {
    it("shows every section with its address and description to a user with every permission", async () => {
        renderPage(<AdminPage />, { path: "/admin" });

        expect(await screen.findByRole("heading", { name: "Адміністрування" })).toBeInTheDocument();
        expect(shownSections()).toEqual(allSections.map(([title]) => title));
        for (const [title, address] of allSections) {
            const link = screen.getAllByRole("link").find((item) => within(item).queryByText(title) !== null);
            expect(link).toHaveAttribute("href", address);
        }

        expect(screen.getByText("Хто, коли й що змінив: права, облікові записи, документи.")).toBeInTheDocument();
    });

    it.each([
        [["structure.manage"], ["Організації та підрозділи", "Типи підрозділів"]],
        [["appeals.manage"], ["Теми звернень", "Неробочі дні"]],
        [["users.manage", "users.security"], []],
        [["administration.all"], ["Організації", "Провайдери входу", "Резервні копії", "Обслуговування"]],
        [
            ["users.view", "users.import", "users.export", "audit.view"],
            ["Користувачі", "Журнал аудиту"],
        ],
        [
            ["users.import", "users.export", "audit.view"],
            ["Імпорт і експорт", "Журнал аудиту"],
        ],
    ])("with %j shows only %j", async (permissions, expected) => {
        renderPage(<AdminPage />, { path: "/admin", user: userWith(...permissions) });

        await screen.findByRole("heading", { name: "Адміністрування" });
        expect(shownSections()).toEqual(expected);
    });

    it.each([
        [["users.view"], "/admin/users"],
        [["users.view", "users.import", "users.export"], "/admin/users"],
        [["users.import"], "/admin/users/import"],
        [["users.import", "users.export"], "/admin/users/import"],
        [["roles.manage"], "/admin/roles"],
        [["documents.types"], "/admin/document-types"],
        [["documents.types"], "/admin/document-types"],
        [["documents.journals"], "/admin/registration-journals"],
        [["news.manage"], "/news/manage"],
        [["tickets.manage"], "/admin/requests"],
        [["audit.view"], "/admin/audit"],
    ])("with %j, which open one section, leads straight to %s", async (permissions, address) => {
        renderPage(<AdminPage />, { path: "/admin", user: userWith(...permissions) });

        expect(await navigatedTo()).toBe(address);
    });
});
