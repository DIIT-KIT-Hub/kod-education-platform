import { screen, within } from "@testing-library/react";
import type { ReactNode } from "react";
import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { ManualContext } from "@/features/help/hooks/manualContext";
import { AdministratorRoleName, PermissionReference, SystemRoleReference } from "./RoleReference";

/** The permissions of the catalog, two modules. */
const permissions: Schemas["PermissionDto"][] = [
    { code: "documents.view", module: "Documents", title: "Перегляд документів", description: "Бачити документи підрозділу" },
    { code: "documents.create", module: "Documents", title: "Створення документів", description: "Реєструвати документи" },
    { code: "chats.use", module: "Chats", title: "Чати", description: "Листуватися" },
];

/** The standard roles. */
const roles: Schemas["SystemRoleDto"][] = [
    { code: "system-admin", name: "Системний адміністратор", description: "Усе", permissions: ["administration.all"], isLeadership: false },
    {
        code: "employee",
        name: "Працівник",
        description: "Щоденна робота",
        permissions: ["documents.view", "chats.use"],
        isLeadership: false,
    },
];

/**
 * Renders a part of the manual for a reader who may view documents.
 * @param element The part.
 * @returns The page.
 */
function renderManual(element: ReactNode) {
    const titles = new Map(permissions.map((permission) => [permission.code, permission.title]));
    return renderPage(
        <ManualContext value={{ permissionTitles: titles, has: (code) => code === "documents.view" }}>{element}</ManualContext>,
    );
}

describe("PermissionReference", () => {
    it("lists the permissions by module and marks those the reader has", async () => {
        mockApi("get", "/api/v1/permissions", permissions);
        renderManual(<PermissionReference />);

        expect(await screen.findByRole("heading", { level: 2, name: "Документообіг" })).toBeInTheDocument();
        expect(screen.getByRole("heading", { level: 2, name: "Чати" })).toBeInTheDocument();
        const [documents, chats] = screen.getAllByRole("table");
        const view = within(documents as HTMLElement).getByRole("row", { name: /Перегляд документів/ });
        expect(within(view).getByRole("img", { name: "Є" })).toBeInTheDocument();
        const create = within(documents as HTMLElement).getByRole("row", { name: /Створення документів/ });
        expect(create).toHaveTextContent("Реєструвати документи—");
        expect(within(create).getByRole("rowheader", { name: "Створення документів" })).toBeInTheDocument();
        expect(within(chats as HTMLElement).getAllByRole("row")).toHaveLength(2);
    });
});

describe("SystemRoleReference", () => {
    it("names each standard role with its purpose and default permissions", async () => {
        mockApi("get", "/api/v1/permissions/system-roles", roles);
        renderManual(
            <>
                <SystemRoleReference />
                <p>
                    Адміністратор: <AdministratorRoleName />
                </p>
            </>,
        );

        const employee = await screen.findByRole("row", { name: /Працівник/ });
        expect(within(employee).getByRole("rowheader", { name: "Працівник" })).toBeInTheDocument();
        expect(employee).toHaveTextContent("Перегляд документів, Чати");
        // A permission the catalog does not name is shown by its code.
        expect(screen.getByRole("row", { name: /Системний адміністратор/ })).toHaveTextContent("administration.all");
        expect(screen.getByText("Адміністратор: Системний адміністратор")).toBeInTheDocument();
    });
});
