import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { formatDateTime } from "@/shared/i18n/format";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { json, mockApi } from "@/test/server";
import { OrganizationsPage } from "./OrganizationsPage";

/**
 * An organization of the registry.
 * @param overrides The fields to change.
 * @returns The organization.
 */
function makeOrganization(overrides: Partial<Schemas["OrganizationListItemDto"]> = {}): Schemas["OrganizationListItemDto"] {
    return {
        id: "o-1",
        code: "ORG",
        name: "Перша організація",
        shortName: "ПО",
        state: "Active",
        creationStep: null,
        deleteAfter: null,
        deletionFailedAt: null,
        databaseName: "odc_org_org",
        schemaVersion: "20261111213522_InitialCreate",
        isCurrent: true,
        migratedAt: "2026-11-11T21:40:00Z",
        createdAt: "2026-11-11T21:40:00Z",
        memberCount: 12,
        ownRoles: true,
        ...overrides,
    };
}

/** The fund: suspended. */
const fund = makeOrganization({ id: "o-2", code: "FUND", name: "Фонд", shortName: null, state: "Suspended", memberCount: 3 });

/**
 * The row of an organization.
 * @param name Its name.
 * @returns The row.
 */
async function rowOf(name: string): Promise<HTMLElement> {
    return (await screen.findByText(name)).closest("tr") as HTMLElement;
}

describe("OrganizationsPage", () => {
    it("lists the organizations with their state, people and creation day, each leading to its page", async () => {
        mockApi("get", "/api/v1/organizations", [makeOrganization({ isCurrent: false }), fund]);
        renderPage(<OrganizationsPage />, { path: "/admin/organizations" });

        const org = await rowOf("Перша організація");
        expect(within(org).getByText("Працює")).toBeInTheDocument();
        expect(within(org).getByText("База не оновлена")).toBeInTheDocument();
        expect(within(org).getByText("12")).toBeInTheDocument();
        const suspended = await rowOf("Фонд");
        expect(within(suspended).getByText("Призупинена")).toBeInTheDocument();
        // Suspending, deleting and new passwords are on the page of the organization, away from a slip in a list.
        expect(screen.queryAllByRole("button")).toHaveLength(0);
        expect(screen.getByRole("link", { name: "Нова організація" })).toHaveAttribute("href", "/admin/units/new");
        expect(within(org).getByRole("link", { name: "Перша організація" })).toHaveAttribute("href", "/admin/organizations/ORG");
        expect(within(org).getByText("11.11.2026")).toHaveAttribute("title", formatDateTime("2026-11-11T21:40:00Z"));
    });

    it("follows an organization that is being created until it works", async () => {
        const college = { id: "o-3", code: "COL", name: "Коледж", shortName: null, memberCount: 0 };
        const asked = mockApi("get", "/api/v1/organizations", () =>
            json([
                fund,
                asked.length === 1
                    ? makeOrganization({ ...college, state: "Creating", creationStep: "Schema", isCurrent: false })
                    : makeOrganization(college),
            ]),
        );
        renderPage(<OrganizationsPage />, { path: "/admin/organizations" });

        const creating = await rowOf("Коледж");
        expect(within(creating).getByText("Створюється")).toBeInTheDocument();
        expect(within(creating).getByText("Створення таблиць бази")).toBeInTheDocument();

        await waitFor(() => expect(within(creating).getByText("Працює")).toBeInTheDocument(), { timeout: 4500 });
        expect(within(creating).queryByText("Створення таблиць бази")).not.toBeInTheDocument();
        const answered = asked.length;
        await new Promise((resolve) => setTimeout(resolve, 2500));
        expect(asked).toHaveLength(answered);
    }, 20_000);

    it("marks an organization whose deletion keeps failing and leads to its page for the reason", async () => {
        const deleting = { state: "Deleting", isCurrent: false } as const;
        mockApi("get", "/api/v1/organizations", [
            makeOrganization({ ...deleting, deletionFailedAt: "2026-12-20T10:30:00Z" }),
            makeOrganization({ ...deleting, id: "o-2", code: "FUND", name: "Фонд" }),
        ]);
        renderPage(<OrganizationsPage />, { path: "/admin/organizations" });

        const mark = within(await rowOf("Перша організація")).getByRole("link", { name: "Видалення не вдається" });
        expect(mark).toHaveAttribute("href", "/admin/organizations/ORG");
        expect(mark.title).toContain(formatDateTime("2026-12-20T10:30:00Z"));
        expect(within(await rowOf("Фонд")).queryByText("Видалення не вдається")).not.toBeInTheDocument();
    });

    it("sums up the registry", async () => {
        mockApi("get", "/api/v1/organizations", [makeOrganization(), fund]);
        renderPage(<OrganizationsPage />, { path: "/admin/organizations" });

        await rowOf("Фонд");
        const figure = (label: string) => screen.getByText(label, { selector: "div > span" }).parentElement as HTMLElement;
        expect(within(figure("Організації")).getByText("2")).toBeInTheDocument();
        expect(within(figure("Працюють")).getByText("1")).toBeInTheDocument();
        expect(within(figure("Призупинено")).getByText("1")).toBeInTheDocument();
        expect(within(figure("Усього працівників")).getByText("15")).toBeInTheDocument();
    });
});
