import { screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { formatDateTime } from "@/shared/i18n/format";
import type { Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { json, mockApi, problem } from "@/test/server";
import { answerConfirm, clearToastsAfterEach, findToast, toastTone } from "@/features/admin/testing/helpers";
import { OrganizationPage } from "./OrganizationPage";

clearToastsAfterEach();

/**
 * A person of the organization.
 * @param overrides The fields to change.
 * @returns The person.
 */
function makePerson(overrides: Partial<Schemas["OrganizationPersonDto"]> = {}): Schemas["OrganizationPersonDto"] {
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
function makeDetails(overrides: Partial<Schemas["OrganizationDetailsDto"]> = {}): Schemas["OrganizationDetailsDto"] {
    const hr = makePerson();
    return {
        id: "o-1",
        code: "ORG",
        name: "Перша організація",
        shortName: "ПО",
        state: "Active",
        creationStep: null,
        deleteAfter: null,
        deletionGraceDays: 7,
        deletionError: null,
        deletionFailedAt: null,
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
            chats: 2,
            signedFiles: 6,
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

/** The answer about the backups: none is known yet. */
let backupStatus: Schemas["BackupStatusDto"];

beforeEach(() => {
    backupStatus = { scheduleEnabled: true, scheduleHour: 2, warnAfterHours: 36, targets: [] };
});

/**
 * Renders the page of the organization.
 * @returns The rendered page.
 */
function renderOrganization() {
    mockApi("get", "/api/v1/backups/status", backupStatus);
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
        expect(within(figure("Працівники")).getByText("3")).toBeInTheDocument();
        expect(figure("Працівники")).toHaveAttribute("href", "/o/ORG/admin/users");
        expect(within(figure("Не активували обліковий запис")).getByText("1")).toBeInTheDocument();
        expect(within(figure("Підрозділи")).getByText("15")).toBeInTheDocument();
        expect(within(figure("Документи")).getByText("7")).toBeInTheDocument();
        expect(figure("Документи")).toHaveAttribute("href", "/o/ORG/documents");
        const facts = within(await cardOf("Відомості"));
        expect(facts.getByText("Гості з інших організацій").nextElementSibling).toHaveTextContent("1");
        expect(facts.getByText("Входили за останні 30 днів").nextElementSibling).toHaveTextContent("2");
        expect(facts.queryByText("Повна назва")).not.toBeInTheDocument();
        expect(within(await cardOf("База даних і файли")).getByText("odc_org_org")).toBeInTheDocument();
        expect(within(await cardOf("База даних і файли")).getByText(/актуальна/)).toBeInTheDocument();
        expect(within(await cardOf("Адміністратори")).getByText("Поліщук Оксана Василівна")).toBeInTheDocument();
        expect(within(await cardOf("Документи за статусом")).getByText("На розгляді").nextElementSibling).toHaveTextContent("2");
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

        await findToast("Організація «Перша організація» знову працює");
        expect(resumed[0]?.path).toBe("/api/v1/organizations/o-1/resume");
    });

    it("suspends the organization after a confirmation", async () => {
        mockApi("get", "/api/v1/organizations/{code}", makeDetails());
        const suspended = mockApi("post", "/api/v1/organizations/{id}/suspend", 204);
        const page = renderOrganization();

        await page.user.click(await screen.findByRole("button", { name: "Призупинити" }));
        expect(await answerConfirm(page.user, "Призупинити")).toBe("Призупинити «Перша організація»?");

        await findToast("Організацію «Перша організація» призупинено");
        expect(suspended).toHaveLength(1);
    });

    it("says that an unknown organization is not found", async () => {
        mockApi("get", "/api/v1/organizations/{code}", () => problem(404, "not_found", "Організацію не знайдено."));
        renderOrganization();

        expect(await screen.findByText("Можливо, її вже видалено.")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До організацій" })).toHaveAttribute("href", "/admin/organizations");
    });
});

describe("OrganizationPage — states and details", () => {
    afterEach(() => {
        vi.restoreAllMocks();
    });

    /**
     * The details of an organization whose storage is changed.
     * @param storage The changed fields of the storage.
     * @param overrides The other changed fields.
     * @returns The details.
     */
    function withStorage(
        storage: Partial<Schemas["OrganizationDetailsDto"]["storage"]>,
        overrides: Partial<Schemas["OrganizationDetailsDto"]> = {},
    ) {
        const details = makeDetails();
        return makeDetails({ storage: { ...details.storage, ...storage }, ...overrides });
    }

    it("warns that a database behind the schema does not answer, and offers no way into the organization", async () => {
        mockApi("get", "/api/v1/organizations/{code}", withStorage({ isCurrent: false }));
        renderOrganization();

        expect(await screen.findByText(/База організації не оновлена до поточної схеми/)).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Перейти в організацію" })).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Керувати користувачами" })).not.toBeInTheDocument();
        expect(screen.getByText(/потребує оновлення/)).toBeInTheDocument();
        expect(screen.getByText("Працівники").parentElement).not.toHaveAttribute("href");
    });

    it("says when the database could not be read and shows dashes for its figures", async () => {
        mockApi("get", "/api/v1/organizations/{code}", makeDetails({ content: null, administrators: [] }));
        renderOrganization();

        expect(await screen.findByText("Не вдалося прочитати базу організації. Подробиці — у журналі сервера.")).toBeInTheDocument();
        expect(within(screen.getByText("Підрозділи").parentElement as HTMLElement).getByText("—")).toBeInTheDocument();
        expect(within(screen.getByText("Документи").parentElement as HTMLElement).getByText("—")).toBeInTheDocument();
        expect(screen.getByText("Список з'явиться, коли база організації буде доступна.")).toBeInTheDocument();
        expect(screen.queryByRole("heading", { name: "Документи за статусом" })).not.toBeInTheDocument();
    });

    it("follows a creation in the background step by step until the organization works", async () => {
        const answers = [
            makeDetails({ state: "Creating", creationStep: "Database", content: null }),
            makeDetails({ state: "Creating", creationStep: "Schema", content: null }),
            makeDetails(),
        ];
        const asked = mockApi("get", "/api/v1/organizations/{code}", () => json(answers[Math.min(asked.length - 1, 2)] ?? {}));
        renderOrganization();

        expect(await screen.findByText(/Організація створюється у фоні \(крок: Створення бази даних і її ролей\)/)).toBeInTheDocument();
        expect(screen.getAllByText("Створення бази даних і її ролей").length).toBeGreaterThan(0);
        expect(screen.queryByRole("button", { name: "Призупинити" })).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Перейти в організацію" })).not.toBeInTheDocument();

        expect(await screen.findByText(/крок: Створення таблиць бази/, undefined, { timeout: 4500 })).toBeInTheDocument();
        expect(await screen.findByText("Працює", undefined, { timeout: 4500 })).toBeInTheDocument();
        expect(screen.queryByText(/Організація створюється у фоні/)).not.toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Перейти в організацію" })).toBeInTheDocument();

        // A working organization is not asked about again.
        const answered = asked.length;
        await new Promise((resolve) => setTimeout(resolve, 2500));
        expect(asked).toHaveLength(answered);
    }, 20_000);

    it("says that a creation failed when the organization it followed is gone", async () => {
        const asked = mockApi("get", "/api/v1/organizations/{code}", () =>
            asked.length === 1
                ? json(makeDetails({ state: "Creating", creationStep: "Queued", content: null }))
                : problem(404, "organization_not_found", "Організацію не знайдено."),
        );
        renderOrganization();

        expect(await screen.findByText(/крок: У черзі на створення/)).toBeInTheDocument();
        expect(await screen.findByText("Не вдалося створити організацію", undefined, { timeout: 4500 })).toBeInTheDocument();
        expect(screen.getByText(/Організацію не створено/)).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До організацій" })).toHaveAttribute("href", "/admin/organizations");

        // The refusal ends the asking.
        const answered = asked.length;
        await new Promise((resolve) => setTimeout(resolve, 2500));
        expect(asked).toHaveLength(answered);
    }, 20_000);

    it("explains an organization that is being deleted and offers no actions on it", async () => {
        mockApi("get", "/api/v1/organizations/{code}", makeDetails({ state: "Deleting" }));
        renderOrganization();

        expect(await screen.findByText(/Організація видаляється: сервер завершує це у фоні/)).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Призупинити" })).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Відновити" })).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Змінити паролі бази" })).not.toBeInTheDocument();
    });

    it("tells when a decided deletion is carried out and offers to cancel it or to delete now", async () => {
        const asked = mockApi(
            "get",
            "/api/v1/organizations/{code}",
            makeDetails({ state: "Deleting", deleteAfter: "2100-01-08T10:30:00Z" }),
        );
        renderOrganization();

        const notice = await screen.findByText(/Видалення організації призначено на/);
        expect(notice).toHaveTextContent(formatDateTime("2100-01-08T10:30:00Z"));
        expect(screen.getByText("Видалення призначено")).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Скасувати видалення" })).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Видалити зараз" })).toBeInTheDocument();

        // Nothing happens in the background for days: the page does not keep asking.
        await new Promise((resolve) => setTimeout(resolve, 2500));
        expect(asked).toHaveLength(1);
    }, 20_000);

    it("shows why the last attempt to finish a deletion failed and when", async () => {
        const details = makeDetails({
            state: "Deleting",
            deletionError: "PostgresException: 42501: must be owner of database odc_org_org",
            deletionFailedAt: "2026-11-12T10:30:00Z",
        });
        mockApi("get", "/api/v1/organizations/{code}", details);
        renderOrganization();

        const notice = await screen.findByText(/остання спроба .* не вдалася: PostgresException: 42501: must be owner/);
        expect(notice).toHaveTextContent(formatDateTime("2026-11-12T10:30:00Z"));
        expect(notice).toHaveTextContent("Сервер спробує ще раз сам");
    });

    it("tells that an organization without an administrator of its own is run by the platform", async () => {
        mockApi("get", "/api/v1/organizations/{code}", makeDetails({ administrators: [] }));
        renderOrganization();

        expect(
            await screen.findByText("В організації немає власного адміністратора: нею керують адміністратори всіх організацій."),
        ).toBeInTheDocument();
    });

    it("describes the database and the files, also when little is known", async () => {
        mockApi("get", "/api/v1/organizations/{code}", makeDetails());
        renderOrganization();

        const storage = await cardOf("База даних і файли");
        expect(within(storage).getByText("Власні (власник і застосунок)")).toBeInTheDocument();
        expect(within(storage).getByText("InitialCreate")).toBeInTheDocument();
        expect(within(storage).getByText(/міграція від 11 листопада 2026/)).toBeInTheDocument();
        expect(within(storage).getByText(/2 КБ · 3 файли/)).toBeInTheDocument();
    });

    it("shows dashes and the master account for a database nobody measured", async () => {
        mockApi(
            "get",
            "/api/v1/organizations/{code}",
            withStorage({ schemaVersion: "handmade", databaseSize: null, ownRoles: false, migratedAt: null, fileCount: 1 }),
        );
        renderOrganization();

        const storage = await cardOf("База даних і файли");
        expect(within(storage).getByText("Обліковий запис головної бази")).toBeInTheDocument();
        expect(within(storage).getByText("handmade")).toBeInTheDocument();
        expect(within(storage).getByText("Розмір бази").nextElementSibling).toHaveTextContent("—");
        expect(within(storage).getByText("Базу оновлено").nextElementSibling).toHaveTextContent("—");
        expect(within(storage).getByText(/2 КБ · 1 файл$/)).toBeInTheDocument();
        expect(within(storage).queryByText(/міграція від/)).not.toBeInTheDocument();
    });

    it("says that only some of the people are listed and pages through them", async () => {
        const people = Array.from({ length: 12 }, (_, index) =>
            makePerson({ id: `u-${index}`, fullName: `Працівник ${String(index + 1).padStart(2, "0")}`, email: `p${index}@odc.local` }),
        );
        mockApi("get", "/api/v1/organizations/{code}", makeDetails({ memberCount: 25, people }));
        const page = renderOrganization();

        const card = await cardOf("Люди");
        expect(within(card).getByText("Показано 12 з 25, упорядковано за прізвищем.")).toBeInTheDocument();
        expect(within(card).getByText("Працівник 10")).toBeInTheDocument();
        expect(within(card).queryByText("Працівник 11")).not.toBeInTheDocument();
        await page.user.click(within(card).getByRole("link", { name: "2" }));

        expect(await within(card).findByText("Працівник 11")).toBeInTheDocument();
        expect(within(card).queryByText("Працівник 01")).not.toBeInTheDocument();
    });

    it("sorts the whole list of people and pages the administrators", async () => {
        const people = Array.from({ length: 11 }, (_, index) =>
            makePerson({ id: `u-${index}`, fullName: `Працівник ${index + 10}`, email: `p${index}@odc.local` }),
        );
        mockApi("get", "/api/v1/organizations/{code}", makeDetails({ memberCount: 11, people, administrators: people }));
        const page = renderOrganization();

        const card = await cardOf("Люди");
        await page.user.click(within(card).getByRole("button", { name: "Людина" }));
        await page.user.click(within(card).getByRole("button", { name: "Людина" }));
        expect(await within(card).findByText("Працівник 20")).toBeInTheDocument();
        expect(within(card).queryByText("Працівник 10")).not.toBeInTheDocument();

        const administrators = await cardOf("Адміністратори");
        expect(within(administrators).queryByText("Працівник 20")).not.toBeInTheDocument();
        await page.user.click(within(administrators).getByRole("button", { name: "Наступна сторінка" }));
        expect(within(administrators).getByText("Працівник 20")).toBeInTheDocument();
    });

    it("shows people without a position or a sign-in as such, and says when there is nobody or nobody matches", async () => {
        mockApi(
            "get",
            "/api/v1/organizations/{code}",
            makeDetails({ people: [makePerson({ position: null, unit: null, lastSignInAt: null })], memberCount: 1 }),
        );
        const page = renderOrganization();

        const card = await cardOf("Люди");
        expect(within(card).getByText("Входів не було")).toBeInTheDocument();
        expect(within(card).getAllByText("—").length).toBeGreaterThan(0);
        expect(within(card).getByText("Усі, хто обіймає посаду в організації.")).toBeInTheDocument();
        await page.user.type(within(card).getByRole("searchbox"), "nobody-by-this");

        expect(await within(card).findByText("Нікого не знайдено")).toBeInTheDocument();
        expect(within(card).getByText("Змініть пошук.")).toBeInTheDocument();
        await page.user.click(within(card).getByRole("button", { name: "Скинути фільтри" }));
        expect(await within(card).findByText("Входів не було")).toBeInTheDocument();
    });

    it("says when the organization has no people yet", async () => {
        mockApi("get", "/api/v1/organizations/{code}", makeDetails({ people: [], memberCount: 0 }));
        renderOrganization();

        expect(await within(await cardOf("Люди")).findByText("Людей ще немає")).toBeInTheDocument();
    });

    it("names events it does not know by their code and says when there are none", async () => {
        const [event] = makeDetails().recentEvents;
        mockApi(
            "get",
            "/api/v1/organizations/{code}",
            makeDetails({ recentEvents: event ? [{ ...event, action: "something.unknown", userName: null }] : [] }),
        );
        renderOrganization();

        expect(await within(await cardOf("Останні події")).findByText("something.unknown")).toBeInTheDocument();
    });

    it("leaves out the unnamed data changes while there are named events", async () => {
        const [event] = makeDetails().recentEvents as [Schemas["OrganizationDetailsDto"]["recentEvents"][number]];
        const change = { ...event, id: "e-2", action: "data.changed", details: "SaveSomething" };
        mockApi("get", "/api/v1/organizations/{code}", makeDetails({ recentEvents: [change, event] }));
        renderOrganization();

        const card = within(await cardOf("Останні події"));
        expect(card.getByText("Призупинено організацію", { exact: false })).toBeInTheDocument();
        expect(card.getAllByRole("listitem")).toHaveLength(1);
    });

    it("says when there are no events yet", async () => {
        mockApi("get", "/api/v1/organizations/{code}", makeDetails({ recentEvents: [] }));
        renderOrganization();

        expect(await within(await cardOf("Останні події")).findByText("Подій ще немає.")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Увесь журнал" })).toHaveAttribute("href", "/admin/audit");
    });

    it("opens the organization itself and its user administration with a full load", async () => {
        const assign = vi.fn();
        mockApi("get", "/api/v1/organizations/{code}", makeDetails());
        const page = renderOrganization();
        const enter = await screen.findByRole("button", { name: "Перейти в організацію" });

        // Relative requests resolve against the location: stub it only once the page has loaded.
        vi.spyOn(window, "location", "get").mockReturnValue({ ...window.location, assign });
        await page.user.click(enter);
        expect(assign).toHaveBeenLastCalledWith("/o/ORG/");
        await page.user.click(screen.getByRole("button", { name: "Керувати користувачами" }));
        expect(assign).toHaveBeenLastCalledWith("/o/ORG/admin/users");
    });

    it("deletes a suspended organization at once and leaves its page", async () => {
        mockApi("get", "/api/v1/organizations/{code}", makeDetails({ state: "Suspended", content: null }));
        const deleted = mockApi("delete", "/api/v1/organizations/{id}", 204);
        const page = renderOrganization();

        await page.user.click(await screen.findByRole("button", { name: "Видалити" }));
        const dialog = (await screen.findByRole("heading", { name: "Видалити організацію назавжди?" })).closest("dialog") as HTMLElement;
        await page.user.type(within(dialog).getByRole("textbox", { name: /Введіть код організації \(ORG\)/ }), "org");
        // Without the choice the deletion is only decided: it waits for the days of grace.
        expect(within(dialog).getByRole("button", { name: "Призначити видалення" })).toBeEnabled();
        await page.user.click(within(dialog).getByRole("checkbox", { name: /Видалити зараз/ }));
        await page.user.click(within(dialog).getByRole("button", { name: "Видалити назавжди" }));

        await findToast("Організацію «Перша організація» видалено");
        expect(await navigatedTo()).toBe("/admin/organizations");
        expect(deleted[0]?.query.get("confirmation")).toBe("org");
    });

    it("shows why a resume failed", async () => {
        mockApi("get", "/api/v1/organizations/{code}", makeDetails({ state: "Suspended", content: null }));
        mockApi("post", "/api/v1/organizations/{id}/resume", () => problem(409, "not_ready", "База недоступна."));
        const page = renderOrganization();

        await page.user.click(await screen.findByRole("button", { name: "Відновити" }));

        expect(await toastTone("База недоступна.")).toBe("error");
    });
});

describe("OrganizationPage: the backup", () => {
    it("shows the newest good backup and asks for another one", async () => {
        const details = makeDetails();
        const good: Schemas["BackupRunDto"] = {
            id: "r-1",
            organizationId: details.id,
            code: details.code,
            trigger: "Scheduled",
            requestedBy: null,
            startedAt: "2026-12-25T00:00:00Z",
            finishedAt: "2026-12-25T00:05:00Z",
            outcome: "Succeeded",
            folder: "ORG-20261225-000000-scheduled",
            sizeBytes: 2048,
            verifiedAt: "2026-12-25T00:06:00Z",
            problem: null,
        };
        backupStatus = {
            ...backupStatus,
            targets: [
                {
                    organizationId: details.id,
                    code: details.code,
                    name: details.name,
                    needsAttention: false,
                    newestGood: good,
                    newest: good,
                },
            ],
        };
        mockApi("get", "/api/v1/organizations/{code}", details);
        const asked = mockApi("post", "/api/v1/backups", () => json({ id: "r-2" }, 202));
        const page = renderOrganization();

        const card = await cardOf("Резервна копія");
        expect(await within(card).findByText("Гаразд")).toBeInTheDocument();
        expect(within(card).getByText(formatDateTime(good.startedAt))).toBeInTheDocument();
        await page.user.click(within(card).getByRole("button", { name: "Створити резервну копію зараз" }));

        await findToast("Резервну копію замовлено: сервер створить її у фоні");
        expect(asked.map((call) => call.body)).toEqual([{ organizationId: details.id }]);
    });

    it("shows no backup of an organization being deleted", async () => {
        mockApi("get", "/api/v1/organizations/{code}", makeDetails({ state: "Deleting" }));
        renderOrganization();

        await cardOf("База даних і файли");
        expect(screen.queryByRole("heading", { name: "Резервна копія" })).not.toBeInTheDocument();
    });
});
