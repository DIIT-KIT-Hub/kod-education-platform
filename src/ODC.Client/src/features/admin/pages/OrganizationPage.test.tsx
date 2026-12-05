import { screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { answerConfirm, clearToastsAfterEach, findToast } from "@/features/admin/testing";
import { OrganizationPage } from "./OrganizationPage";

clearToastsAfterEach();

/**
 * A person of the organization.
 * @param overrides The fields to change.
 * @returns The person.
 */
function makePerson(overrides: Partial<Schemas["OrganizationPerson"]> = {}): Schemas["OrganizationPerson"] {
    return {
        id: "u-1",
        fullName: "Поліщук Оксана Василівна",
        email: "hr@odc.local",
        photoId: null,
        position: "Інспектор з кадрів",
        unit: "Відділ кадрів",
        isActive: true,
        awaitsActivation: false,
        lastSignInAt: null,
        ...overrides,
    };
}

/**
 * An organization in detail.
 * @param overrides The fields to change.
 * @returns The organization.
 */
function makeDetails(overrides: Partial<Schemas["OrganizationDetails"]> = {}): Schemas["OrganizationDetails"] {
    const hr = makePerson();
    return {
        id: "o-1",
        code: "ORG",
        name: "Перша організація",
        shortName: "ПО",
        state: "Active",
        createdAt: "2026-11-11T21:40:00Z",
        updatedAt: "2026-11-12T08:00:00Z",
        storage: {
            databaseName: "odc_org_org",
            databaseSize: 9_877_183,
            schemaVersion: "20261111213522_InitialCreate",
            isCurrent: true,
            migratedAt: "2026-11-11T21:40:00Z",
            ownRoles: true,
            fileSize: 2048,
            fileCount: 3,
        },
        memberCount: 3,
        guestCount: 1,
        content: {
            units: 15,
            documents: 7,
            documentsByStatus: { InSigning: 2, Signed: 5 },
            news: 4,
            chats: 2,
            activeLast30Days: 2,
            awaitingActivation: 1,
            blocked: 1,
            lastActivityAt: "2026-11-12T09:00:00Z",
        },
        administrators: [hr],
        people: [
            hr,
            makePerson({
                id: "u-2",
                fullName: "Коваленко Марія Андріївна",
                email: "engineer@odc.local",
                position: "Інженер",
                unit: "Відділ розробки",
                awaitsActivation: true,
            }),
            makePerson({
                id: "u-3",
                fullName: "Мельник Наталія Петрівна",
                email: "deputy@odc.local",
                position: "Заступник",
                unit: "Дирекція",
                isActive: false,
            }),
        ],
        recentEvents: [
            {
                id: "e-1",
                occurredAt: "2026-11-12T09:00:00Z",
                action: "organizations.suspended",
                userName: "Системний Адміністратор",
                userPhotoId: null,
                details: "Призупинено організацію ORG",
            },
        ],
        ...overrides,
    };
}

/**
 * Renders the page of the organization.
 * @returns The rendered page.
 */
function renderOrganization() {
    return renderPage(<OrganizationPage />, { path: "/admin/organizations/:code", url: "/admin/organizations/ORG" });
}

/**
 * The card with a heading.
 * @param title The heading.
 * @returns The card.
 */
async function cardOf(title: string): Promise<HTMLElement> {
    return (await screen.findByRole("heading", { name: title })).closest("section, article, div[class*='card']") as HTMLElement;
}

describe("OrganizationPage", () => {
    it("shows the key figures, the registry, the database, the administrators and the events", async () => {
        mockApi("get", "/api/v1/organizations/{code}", makeDetails());
        renderOrganization();

        expect(await screen.findByRole("heading", { level: 1, name: "Перша організація" })).toBeInTheDocument();
        expect(screen.getByText("Працює")).toBeInTheDocument();
        const figure = (label: string) => screen.getByText(label).parentElement as HTMLElement;
        expect(within(figure("Працівників")).getByText("3")).toBeInTheDocument();
        expect(figure("Працівників")).toHaveAttribute("href", "/o/ORG/admin/users");
        expect(within(figure("Документів")).getByText("7")).toBeInTheDocument();
        expect(within(figure("Гостей з інших організацій")).getByText("1")).toBeInTheDocument();
        expect(within(await cardOf("База даних і файли")).getByText("odc_org_org")).toBeInTheDocument();
        expect(within(await cardOf("База даних і файли")).getByText(/актуальна/)).toBeInTheDocument();
        expect(within(await cardOf("Адміністратори")).getByText("Поліщук Оксана Василівна")).toBeInTheDocument();
        expect(within(await cardOf("Документи за станом")).getByText("На підписанні").nextElementSibling).toHaveTextContent("2");
        expect(within(await cardOf("Останні події")).getByText("Призупинено організацію", { exact: false })).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Призупинити" })).toBeInTheDocument();
    });

    it("lists the people with their state and finds them", async () => {
        mockApi("get", "/api/v1/organizations/{code}", makeDetails());
        const page = renderOrganization();

        const people = await cardOf("Люди");
        expect(within(people).getByText("Очікує активації")).toBeInTheDocument();
        expect(within(people).getByText("Заблоковано")).toBeInTheDocument();
        await page.user.type(within(people).getByRole("searchbox"), "розробки");

        expect(await within(people).findByText("Коваленко Марія Андріївна")).toBeInTheDocument();
        await expect.poll(() => within(people).queryByText("Мельник Наталія Петрівна")).toBeNull();
    });

    it("explains a suspended organization and offers to resume it", async () => {
        mockApi(
            "get",
            "/api/v1/organizations/{code}",
            makeDetails({ state: "Suspended", content: null, administrators: [], recentEvents: [] }),
        );
        const resumed = mockApi("post", "/api/v1/organizations/{id}/resume", 204);
        const page = renderOrganization();

        expect(await screen.findByText(/Організацію призупинено/)).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Перейти в організацію" })).not.toBeInTheDocument();
        expect(screen.getByText("Список з'явиться, коли база організації буде доступна.")).toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Відновити" }));

        await findToast("Організація «Перша організація» знову працює.");
        expect(resumed[0]?.path).toBe("/api/v1/organizations/o-1/resume");
    });

    it("suspends the organization after a confirmation", async () => {
        mockApi("get", "/api/v1/organizations/{code}", makeDetails());
        const suspended = mockApi("post", "/api/v1/organizations/{id}/suspend", 204);
        const page = renderOrganization();

        await page.user.click(await screen.findByRole("button", { name: "Призупинити" }));
        expect(await answerConfirm(page.user, "Призупинити")).toBe("Призупинити «Перша організація»?");

        await findToast("Організацію «Перша організація» призупинено.");
        expect(suspended).toHaveLength(1);
    });

    it("says that an unknown organization is not found", async () => {
        mockApi("get", "/api/v1/organizations/{code}", () => problem(404, "not_found", "Організацію не знайдено."));
        renderOrganization();

        expect(await screen.findByText("Можливо, її видалено.")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До організацій" })).toHaveAttribute("href", "/admin/organizations");
    });
});
