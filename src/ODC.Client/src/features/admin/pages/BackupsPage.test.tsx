import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makePage, type Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { json, mockApi, problem } from "@/test/server";
import { choose, findToast } from "@/features/admin/testing/helpers";
import { BackupsPage } from "./BackupsPage";

/**
 * A backup of the platform.
 * @param overrides The fields to change.
 * @returns The backup.
 */
function makeRun(overrides: Partial<Schemas["BackupRunDto"]> = {}): Schemas["BackupRunDto"] {
    return {
        id: "r-1",
        organizationId: null,
        code: "platform",
        trigger: "Scheduled",
        requestedBy: null,
        startedAt: "2026-12-25T00:00:00Z",
        finishedAt: "2026-12-25T00:05:00Z",
        outcome: "Succeeded",
        folder: "platform-20261225-000000-scheduled",
        sizeBytes: 2048,
        verifiedAt: "2026-12-25T00:05:00Z",
        problem: null,
        ...overrides,
    };
}

/** A failed backup of the fund. */
const failed = makeRun({
    id: "r-2",
    organizationId: "o-2",
    code: "FUND",
    outcome: "Failed",
    folder: null,
    sizeBytes: null,
    verifiedAt: null,
    problem: "IOException: disk full",
});

/**
 * The newest backups: a good one of the platform, a failure of the fund.
 * @param overrides The fields to change.
 * @returns The status.
 */
function makeStatus(overrides: Partial<Schemas["BackupStatusDto"]> = {}): Schemas["BackupStatusDto"] {
    return {
        scheduleEnabled: true,
        scheduleHour: 2,
        warnAfterHours: 36,
        targets: [
            { organizationId: null, code: "platform", name: null, needsAttention: false, newestGood: makeRun(), newest: makeRun() },
            { organizationId: "o-2", code: "FUND", name: "Фонд", needsAttention: true, newestGood: null, newest: failed },
        ],
        ...overrides,
    };
}

describe("BackupsPage", () => {
    it("shows what needs attention first and every backup with its outcome", async () => {
        mockApi("get", "/api/v1/backups/status", makeStatus());
        mockApi("get", "/api/v1/backups", makePage([failed, makeRun()]));
        renderPage(<BackupsPage />, { path: "/admin/backups" });

        const summary = await screen.findByRole("table", { name: "Останні копії" });
        const rows = within(summary).getAllByRole("row").slice(1);
        expect(rows[0]).toHaveTextContent("Фонд");
        expect(rows[0]).toHaveTextContent("Остання спроба не вдалася");
        expect(rows[1]).toHaveTextContent("Гаразд");
        expect(screen.getByRole("alert")).toHaveTextContent("Перевірте резервні копії");
        expect(screen.getByText("Кабінет створює копії щодня о 02:00 за Києвом.")).toBeInTheDocument();
        const all = await screen.findByRole("table", { name: "Усі копії" });
        expect(within(all).getByText("IOException: disk full")).toBeInTheDocument();
        expect(within(all).getByText("platform-20261225-000000-scheduled")).toBeInTheDocument();
    });

    it("says that the schedule is off and warns of nothing while everything is in order", async () => {
        const status = makeStatus();
        mockApi("get", "/api/v1/backups/status", { ...status, scheduleEnabled: false, targets: status.targets.slice(0, 1) });
        mockApi("get", "/api/v1/backups", makePage([]));
        renderPage(<BackupsPage />, { path: "/admin/backups" });

        expect(await screen.findByText(/Щоденні копії вимкнено/)).toBeInTheDocument();
        expect(await screen.findByText("Копій ще немає")).toBeInTheDocument();
        expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    });

    it("sorts the newest backups here and every backup on the server, apart from each other", async () => {
        mockApi("get", "/api/v1/backups/status", makeStatus());
        const asked = mockApi("get", "/api/v1/backups", makePage([makeRun()]));
        const page = renderPage(<BackupsPage />, { path: "/admin/backups" });

        const summary = await screen.findByRole("table", { name: "Останні копії" });
        await page.user.click(within(summary).getByRole("button", { name: "Статус" }));
        await waitFor(() => expect(within(summary).getAllByRole("row")[1]).toHaveTextContent("Гаразд"));
        expect(asked.at(-1)?.query.has("SortBy")).toBe(false);

        const all = await screen.findByRole("table", { name: "Усі копії" });
        for (const [title, key] of [
            ["Що копіюється", "what"],
            ["Коли", "when"],
            ["Розмір", "size"],
            ["Результат", "outcome"],
            ["Перевірено читанням", "verified"],
        ] as const) {
            await page.user.click(within(all).getByRole("button", { name: title }));
            await waitFor(() => expect(asked.at(-1)?.query.get("SortBy")).toBe(key));
        }
    });

    it("asks for a backup of one organization and of the platform", async () => {
        mockApi("get", "/api/v1/backups/status", makeStatus());
        mockApi("get", "/api/v1/backups", makePage([]));
        const asked = mockApi("post", "/api/v1/backups", () => json({ id: "r-3" }, 202));
        const page = renderPage(<BackupsPage />, { path: "/admin/backups" });

        await page.user.click(await screen.findByRole("button", { name: "Створити зараз: Фонд" }));
        await findToast("Резервну копію замовлено: сервер створить її у фоні");
        await page.user.click(await screen.findByRole("button", { name: "Створити зараз: Платформа" }));

        await expect.poll(() => asked.map((call) => call.body)).toEqual([{ organizationId: "o-2" }, { organizationId: null }]);
    });

    it("opens an organization by a press in its row, never by the button of the row", async () => {
        mockApi("get", "/api/v1/backups/status", makeStatus());
        mockApi("get", "/api/v1/backups", makePage([]));
        mockApi("post", "/api/v1/backups", () => json({ id: "r-3" }, 202));
        const page = renderPage(<BackupsPage />, { path: "/admin/backups" });

        await page.user.click(await screen.findByRole("button", { name: "Створити зараз: Фонд" }));
        await findToast("Резервну копію замовлено: сервер створить її у фоні");
        expect(screen.queryByTestId("location")).not.toBeInTheDocument();

        await page.user.click(screen.getByText("Остання спроба не вдалася"));
        expect(await navigatedTo()).toBe("/admin/organizations/FUND");
    });

    it("shows the refusal while the same backup is under way", async () => {
        mockApi("get", "/api/v1/backups/status", makeStatus());
        mockApi("get", "/api/v1/backups", makePage([]));
        mockApi("post", "/api/v1/backups", problem(409, "backup_in_progress", "Ця резервна копія вже створюється."));
        const page = renderPage(<BackupsPage />, { path: "/admin/backups" });

        await page.user.click(await screen.findByRole("button", { name: "Створити зараз: Фонд" }));

        await findToast("Ця резервна копія вже створюється.");
    });

    it("filters by an organization and by the platform", async () => {
        mockApi("get", "/api/v1/backups/status", makeStatus());
        const asked = mockApi("get", "/api/v1/backups", makePage([makeRun()]));
        const page = renderPage(<BackupsPage />, { path: "/admin/backups" });

        await screen.findByRole("table", { name: "Останні копії" });
        await choose(page.user, screen.getByRole("combobox", { name: "Чиї копії показати" }), "Фонд");
        await expect.poll(() => asked.at(-1)?.query.get("OrganizationId")).toBe("o-2");
        await choose(page.user, screen.getByRole("combobox", { name: "Чиї копії показати" }), "Платформа");

        await expect.poll(() => asked.at(-1)?.query.get("Platform")).toBe("true");
        expect(asked.at(-1)?.query.has("OrganizationId")).toBe(false);
    });
});
