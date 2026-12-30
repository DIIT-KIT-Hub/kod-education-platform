import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import type { UserEvent } from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { answerConfirm, clearToastsAfterEach, findToast } from "@/features/admin/testing/helpers";
import { makeRunning, makeWindow, testNow } from "@/features/admin/testing/maintenance";
import { makePage, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { json, mockApi, problem } from "@/test/server";
import { MaintenancePage } from "./MaintenancePage";

/** The address of the windows. */
const windowsPath = "/api/v1/maintenance/windows";

/**
 * Describes the server: its windows, its limits and what every page is told.
 * @param windows The windows, the open one first.
 * @param status What differs in the state of the cabinet.
 * @returns The questions about the windows, as they come.
 */
function serve(windows: Schemas["MaintenanceWindowDto"][], status: Partial<Schemas["MaintenanceStatusDto"]> = {}) {
    const open = windows.find((item) => item.isOpen);
    const asked = mockApi("get", windowsPath, makePage(windows));
    mockApi("get", "/api/v1/maintenance/limits", { longestWindowHours: 72, longestNoticeDays: 90 });
    mockApi("get", "/api/v1/maintenance", {
        now: testNow.toISOString(),
        phase: open?.phase ?? "None",
        window: open
            ? {
                  id: open.id,
                  mode: open.mode,
                  startsAt: open.startsAt,
                  endsAt: open.endsAt,
                  endsAutomatically: open.endsAutomatically,
                  overrun: open.overrun,
                  message: open.messageUk,
              }
            : null,
        canManage: true,
        bypass: false,
        ...status,
    });
    return asked;
}

/**
 * Types a day into a field.
 * @param user The simulated user.
 * @param name The label of the field.
 * @param day The day as people write it.
 */
async function typeDay(user: UserEvent, name: RegExp, day: string): Promise<void> {
    const field = screen.getByRole("textbox", { name });
    await user.clear(field);
    await user.type(field, day);
    await user.tab();
}

/**
 * Sets a time field.
 * @param name The label of the field.
 * @param time The time.
 */
function setTime(name: RegExp, time: string): void {
    fireEvent.change(screen.getByLabelText(name), { target: { value: time } });
}

/**
 * Fills the start and the end of a new window: 28 December, 22:00 to 23:30.
 * @param user The simulated user.
 */
async function fillPlan(user: UserEvent): Promise<void> {
    await screen.findByRole("form", { name: "Нове обслуговування" });
    await typeDay(user, /День початку/, "28.12.2026");
    setTime(/Час початку/, "22:00");
    await typeDay(user, /День завершення/, "28.12.2026");
    setTime(/Час завершення/, "23:30");
}

describe("MaintenancePage", () => {
    clearToastsAfterEach();
    beforeEach(() => {
        vi.useFakeTimers({ toFake: ["Date"], now: testNow });
    });
    afterEach(() => {
        vi.useRealTimers();
    });

    it("plans a window and says what people will see", async () => {
        serve([]);
        const asked = mockApi("post", windowsPath, () => json({ id: "w-1" }, 201));
        const page = renderPage(<MaintenancePage />, { path: "/admin/maintenance" });

        expect(await screen.findByText("Кабінет працює у звичайному режимі.")).toBeInTheDocument();
        await fillPlan(page.user);
        await page.user.click(screen.getByRole("radio", { name: "Пізніше, до початку" }));
        await page.user.click(screen.getByRole("button", { name: "За 24 год" }));

        // 24 hours before the start is this very moment: nothing is left to wait for.
        expect(screen.getByText("До початку лишилося менше часу. Оберіть «Одразу» або вкажіть інший день.")).toBeInTheDocument();
        await typeDay(page.user, /День попередження/, "28.12.2026");
        setTime(/Час попередження/, "09:00");
        expect(screen.getByText("Із 28 грудня, 22:00 до ~23:30 кабінет працюватиме лише на читання.")).toBeInTheDocument();
        expect(screen.getByText("Попередження побачать усі з 28 грудня, 09:00.")).toBeInTheDocument();
        await page.user.type(screen.getByRole("textbox", { name: "Повідомлення українською" }), "Оновлюємо кабінет.");
        await page.user.click(screen.getByRole("button", { name: "Запланувати обслуговування" }));

        await findToast("Обслуговування заплановано");
        expect(asked.map((call) => call.body)).toEqual([
            {
                mode: "ReadOnly",
                startsAt: "2026-12-28T20:00:00.000Z",
                endsAt: "2026-12-28T21:30:00.000Z",
                announcedFrom: "2026-12-28T07:00:00.000Z",
                endsAutomatically: false,
                messageUk: "Оновлюємо кабінет.",
                messageEn: null,
            },
        ]);
    });

    it("begins one now only after a question", async () => {
        serve([]);
        const asked = mockApi("post", windowsPath, () => json({ id: "w-1" }, 201));
        const page = renderPage(<MaintenancePage />, { path: "/admin/maintenance" });

        await page.user.click(await screen.findByRole("radio", { name: "Зараз" }));
        await page.user.click(screen.getByRole("button", { name: "1 год" }));
        expect(screen.queryByRole("radiogroup", { name: "Коли попередити" })).not.toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Почати обслуговування" }));
        expect(await answerConfirm(page.user, "Скасувати")).toBe("Почати обслуговування зараз?");
        expect(asked).toHaveLength(0);

        await page.user.click(screen.getByRole("button", { name: "Почати обслуговування" }));
        await answerConfirm(page.user, "Почати зараз");

        await findToast("Обслуговування розпочато");
        expect(asked[0]?.body).toMatchObject({ startsAt: null, announcedFrom: null, endsAt: "2026-12-27T21:00:00.000Z" });
    });

    it("asks before a full closure", async () => {
        serve([]);
        const asked = mockApi("post", windowsPath, () => json({ id: "w-1" }, 201));
        const page = renderPage(<MaintenancePage />, { path: "/admin/maintenance" });

        await fillPlan(page.user);
        await page.user.click(screen.getByRole("radio", { name: /^Повне закриття/ }));
        expect(screen.getByText("Із 28 грудня, 22:00 до ~23:30 кабінет буде закрито.")).toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Запланувати обслуговування" }));
        expect(await answerConfirm(page.user, "Запланувати закриття")).toBe("Запланувати повне закриття?");

        await expect.poll(() => asked.map((call) => call.body)).toEqual([expect.objectContaining({ mode: "Full" })]);
    });

    it("sends nothing the server would refuse", async () => {
        serve([]);
        const asked = mockApi("post", windowsPath, () => json({ id: "w-1" }, 201));
        const page = renderPage(<MaintenancePage />, { path: "/admin/maintenance" });

        await fillPlan(page.user);
        await screen.findAllByText(/не довше ніж 72 години/);
        setTime(/Час завершення/, "21:00");
        await page.user.click(screen.getByRole("button", { name: "Запланувати обслуговування" }));

        expect(await screen.findByText("Кінець має бути пізнішим за початок.")).toBeInTheDocument();
        expect(screen.getByRole("textbox", { name: /День завершення/ })).toBeInvalid();
        expect(asked).toHaveLength(0);
    });

    it("shows the window somebody else planned first", async () => {
        serve([]);
        mockApi("post", windowsPath, () => {
            serve([makeWindow()]);
            return problem(409, "maintenance_exists", "Обслуговування вже заплановано.");
        });
        const page = renderPage(<MaintenancePage />, { path: "/admin/maintenance" });

        await fillPlan(page.user);
        await page.user.click(screen.getByRole("button", { name: "Запланувати обслуговування" }));

        await findToast("Обслуговування вже заплановано.");
        expect(await screen.findByRole("heading", { name: "Обслуговування заплановано" })).toBeInTheDocument();
        expect(screen.queryByRole("form")).not.toBeInTheDocument();
    });

    it("changes an announced window from the revision it shows", async () => {
        serve([makeWindow()]);
        const asked = mockApi("put", "/api/v1/maintenance/windows/{id}", 204);
        const page = renderPage(<MaintenancePage />, { path: "/admin/maintenance" });

        await page.user.click(await screen.findByRole("button", { name: "Змінити" }));
        await page.user.click(screen.getByRole("button", { name: "2 год" }));
        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));

        await findToast("Обслуговування змінено");
        expect(asked[0]?.path).toBe("/api/v1/maintenance/windows/w-1");
        expect(asked[0]?.body).toMatchObject({ revision: 3, startsAt: "2026-12-28T20:00:00.000Z", endsAt: "2026-12-28T22:00:00.000Z" });
        expect(screen.queryByRole("form")).not.toBeInTheDocument();
    });

    it("keeps what was typed when somebody else changed the window", async () => {
        serve([makeWindow()]);
        const asked = mockApi("put", "/api/v1/maintenance/windows/{id}", (call) => {
            if ((call.body as Schemas["ChangeMaintenanceDto"]).revision === 3) {
                serve([makeWindow({ revision: 4, endsAt: "2026-12-28T23:00:00Z" })]);
                return problem(409, "concurrency", "Дані змінилися.");
            }

            return new Response(null, { status: 204 });
        });
        const page = renderPage(<MaintenancePage />, { path: "/admin/maintenance" });

        await page.user.click(await screen.findByRole("button", { name: "Змінити" }));
        const message = screen.getByRole("textbox", { name: "Повідомлення українською" });
        await page.user.clear(message);
        await page.user.type(message, "Нове повідомлення.");
        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));

        expect(await screen.findByText("Обслуговування щойно змінив хтось інший")).toBeInTheDocument();
        expect(message).toHaveValue("Нове повідомлення.");
        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));

        await findToast("Обслуговування змінено");
        expect(asked.at(-1)?.body).toMatchObject({ revision: 4, messageUk: "Нове повідомлення." });
    });

    it("cancels a window that has not begun", async () => {
        serve([makeWindow()]);
        const asked = mockApi("post", "/api/v1/maintenance/windows/{id}/end", 204);
        const page = renderPage(<MaintenancePage />, { path: "/admin/maintenance" });

        expect(await screen.findByText(/^Початок через 24 години/)).toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Скасувати обслуговування" }));
        expect(await answerConfirm(page.user, "Скасувати обслуговування")).toBe("Скасувати обслуговування?");

        await findToast("Обслуговування скасовано");
        expect(asked).toHaveLength(1);
    });

    it("warns that the work runs over and ends it", async () => {
        serve([makeRunning({ endsAt: "2026-12-27T19:48:00Z", overrun: true })]);
        const asked = mockApi("post", "/api/v1/maintenance/windows/{id}/end", 204);
        const page = renderPage(<MaintenancePage />, { path: "/admin/maintenance" });

        expect(await screen.findByRole("heading", { name: "Кабінет працює лише на читання" })).toBeInTheDocument();
        expect(screen.getByText(/^Плановий кінець минув 12 хвилин тому/)).toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Завершити обслуговування" }));
        await answerConfirm(page.user, "Завершити обслуговування");

        await findToast("Обслуговування завершено");
        expect(asked).toHaveLength(1);
    });

    it("changes no start once the window has begun", async () => {
        serve([makeRunning()]);
        const page = renderPage(<MaintenancePage />, { path: "/admin/maintenance" });

        await page.user.click(await screen.findByRole("button", { name: "Змінити" }));

        expect(screen.getByRole("form", { name: "Зміна обслуговування" })).toBeInTheDocument();
        expect(screen.queryByRole("textbox", { name: /День початку/ })).not.toBeInTheDocument();
        expect(screen.queryByRole("radiogroup", { name: "Коли попередити" })).not.toBeInTheDocument();
        expect(screen.getByText("До ~23:00 кабінет працюватиме лише на читання.")).toBeInTheDocument();
    });

    it("turns the bypass on", async () => {
        serve([makeRunning({ mode: "Full", phase: "Full" })]);
        const asked = mockApi("put", "/api/v1/maintenance/bypass", 204);
        const page = renderPage(<MaintenancePage />, { path: "/admin/maintenance" });

        expect(await screen.findByText(/записується в журнал аудиту/)).toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Працювати в обхід" }));

        await findToast("Обхід увімкнено");
        expect(asked).toHaveLength(1);
    });

    it("turns the bypass off", async () => {
        serve([makeRunning()], { bypass: true });
        const asked = mockApi("delete", "/api/v1/maintenance/bypass", 204);
        const page = renderPage(<MaintenancePage />, { path: "/admin/maintenance" });

        await page.user.click(await screen.findByRole("button", { name: "Вимкнути обхід" }));

        await findToast("Обхід вимкнено");
        expect(asked).toHaveLength(1);
    });

    it("lists the earlier windows with how and by whom they ended", async () => {
        serve([
            makeWindow({
                id: "w-2",
                isOpen: false,
                phase: "None",
                outcome: "Completed",
                createdBy: null,
                endsAutomatically: true,
                endedAt: "2026-12-28T21:30:00Z",
            }),
            makeWindow({ id: "w-3", isOpen: false, phase: "None", outcome: "Cancelled", endedAt: "2026-12-27T12:00:00Z" }),
        ]);
        renderPage(<MaintenancePage />, { path: "/admin/maintenance" });

        const table = await screen.findByRole("table", { name: "Історія обслуговування" });
        const rows = within(table).getAllByRole("row").slice(1);
        expect(rows[0]).toHaveTextContent("28.12.2026, 22:00 – 23:30");
        expect(rows[0]).toHaveTextContent("Завершено");
        expect(rows[0]).toHaveTextContent("оператор сервера");
        expect(rows[0]).toHaveTextContent("автоматично");
        expect(rows[1]).toHaveTextContent("Скасовано");
        expect(rows[1]).toHaveTextContent("27.12.2026, 14:00");
        expect(rows[1]).toHaveTextContent("оператор сервера");
    });

    it("asks the server for the order of every column of the history", async () => {
        const asked = serve([
            makeWindow({ id: "w-2", isOpen: false, phase: "None", outcome: "Completed", endedAt: "2026-12-28T21:30:00Z" }),
        ]);
        const page = renderPage(<MaintenancePage />, { path: "/admin/maintenance" });

        const table = await screen.findByRole("table", { name: "Історія обслуговування" });
        expect(asked.every((call) => !call.query.has("SortBy") && !call.query.has("Descending"))).toBe(true);
        for (const [title, key] of [
            ["Плановий час", "planned"],
            ["Режим", "mode"],
            ["Фактичний кінець", "ended"],
            ["Результат", "outcome"],
            ["Хто запланував", "createdBy"],
            ["Хто завершив", "endedBy"],
        ] as const) {
            await page.user.click(within(table).getByRole("button", { name: title }));
            await waitFor(() => expect(asked.at(-1)?.query.get("SortBy")).toBe(key));
        }

        await page.user.click(within(table).getByRole("button", { name: "Хто завершив" }));
        await waitFor(() => expect(asked.at(-1)?.query.get("Descending")).toBe("true"));
        expect(within(table).queryByRole("link")).not.toBeInTheDocument();
    });

    it.each([
        ["30 хв", "20:30"],
        ["4 год", "00:00"],
    ])("sets the end %s after the start", async (length, end) => {
        serve([]);
        const page = renderPage(<MaintenancePage />, { path: "/admin/maintenance" });
        await screen.findByRole("form", { name: "Нове обслуговування" });
        await typeDay(page.user, /День початку/, "28.12.2026");
        setTime(/Час початку/, "20:00");

        await page.user.click(screen.getByRole("button", { name: length }));

        expect(screen.getByLabelText(/Час завершення/)).toHaveValue(end);
    });

    it("asks for the start before it counts the end or the notice from it", async () => {
        serve([]);
        const page = renderPage(<MaintenancePage />, { path: "/admin/maintenance" });
        await screen.findByRole("form", { name: "Нове обслуговування" });
        await page.user.clear(screen.getByRole("textbox", { name: /День початку/ }));
        await page.user.tab();
        await page.user.click(screen.getByRole("button", { name: "30 хв" }));
        await waitFor(() => expect(screen.getByRole("textbox", { name: /День початку/ })).toBeInvalid());
        expect(screen.getByLabelText(/Час завершення/)).not.toHaveValue("20:30");

        await page.user.click(screen.getByRole("radio", { name: "Пізніше, до початку" }));
        await page.user.click(screen.getByRole("button", { name: "За 3 дні" }));
        expect(screen.getByRole("textbox", { name: /День попередження/ })).not.toHaveValue("25.12.2026");
    });

    it("counts the notice back from the start", async () => {
        serve([]);
        const page = renderPage(<MaintenancePage />, { path: "/admin/maintenance" });
        await screen.findByRole("form", { name: "Нове обслуговування" });
        await typeDay(page.user, /День початку/, "15.01.2027");
        setTime(/Час початку/, "22:00");
        await page.user.click(screen.getByRole("radio", { name: "Пізніше, до початку" }));

        await page.user.click(screen.getByRole("button", { name: "За тиждень" }));
        expect(screen.getByRole("textbox", { name: /День попередження/ })).toHaveValue("08.01.2027");
        await page.user.click(screen.getByRole("button", { name: "За 3 дні" }));
        expect(screen.getByRole("textbox", { name: /День попередження/ })).toHaveValue("12.01.2027");
        expect(screen.getByLabelText(/Час попередження/)).toHaveValue("22:00");
    });

    it("leaves a changed form only after a question, an untouched one at once", async () => {
        serve([makeWindow()]);
        const asked = mockApi("put", "/api/v1/maintenance/windows/{id}", 204);
        const page = renderPage(<MaintenancePage />, { path: "/admin/maintenance" });

        await page.user.click(await screen.findByRole("button", { name: "Змінити" }));
        await page.user.click(screen.getByRole("button", { name: "Не змінювати" }));
        await waitFor(() => expect(screen.queryByRole("form")).not.toBeInTheDocument());

        await page.user.click(screen.getByRole("button", { name: "Змінити" }));
        await page.user.type(screen.getByRole("textbox", { name: "Повідомлення українською" }), " Ще трохи.");
        await page.user.click(screen.getByRole("button", { name: "Не змінювати" }));
        expect(await answerConfirm(page.user, "Скасувати")).toBe("Вийти без збереження?");
        expect(screen.getByRole("textbox", { name: "Повідомлення українською" })).toHaveValue("Оновлюємо кабінет. Ще трохи.");

        await page.user.click(screen.getByRole("button", { name: "Не змінювати" }));
        await answerConfirm(page.user, "Вийти без збереження");
        await waitFor(() => expect(screen.queryByRole("form")).not.toBeInTheDocument());
        expect(asked).toHaveLength(0);
    });

    it("says that the window it changes has ended meanwhile", async () => {
        serve([makeWindow()]);
        mockApi("put", "/api/v1/maintenance/windows/{id}", () => {
            serve([]);
            return problem(409, "concurrency", "Дані змінилися.");
        });
        const page = renderPage(<MaintenancePage />, { path: "/admin/maintenance" });

        await page.user.click(await screen.findByRole("button", { name: "Змінити" }));
        await page.user.click(screen.getByRole("button", { name: "2 год" }));
        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));

        await findToast("Це обслуговування вже завершено.");
        expect(await screen.findByRole("form", { name: "Нове обслуговування" })).toBeInTheDocument();
    });
});
