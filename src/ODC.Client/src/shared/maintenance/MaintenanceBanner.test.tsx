import { act, screen, waitFor } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { makeMaintenance, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { MaintenanceAnnouncer } from "./MaintenanceAnnouncer";
import { MaintenanceBanner } from "./MaintenanceBanner";

/** The server's time as a test begins: noon in Kyiv. */
const noon = Date.parse("2026-12-27T10:00:00Z");

/** A minute in milliseconds. */
const minute = 60_000;

/**
 * Shows the banner of a window with the live region.
 * @param phase The phase the server tells.
 * @param startsIn How many minutes after noon the window begins.
 * @param window Changed fields of the window.
 * @param overrides Changed fields of the state.
 * @returns The page.
 */
function show(
    phase: Schemas["MaintenancePhase"],
    startsIn: number,
    window: Partial<Schemas["MaintenanceWindowNoticeDto"]> = {},
    overrides: Partial<Schemas["MaintenanceStatusDto"]> = {},
) {
    const startsAt = noon + startsIn * minute;
    const times = { startsAt: new Date(startsAt).toISOString(), endsAt: new Date(startsAt + 90 * minute).toISOString() };
    const state = makeMaintenance(phase, { ...times, ...window }, { now: new Date(noon).toISOString(), ...overrides });
    mockApi("get", "/api/v1/maintenance", state);
    return renderPage(
        <>
            <MaintenanceBanner />
            <MaintenanceAnnouncer />
        </>,
    );
}

/**
 * Waits for the banner.
 * @returns The banner.
 */
function banner(): Promise<HTMLElement> {
    return screen.findByRole("region", { name: "Обслуговування кабінету" });
}

/**
 * Lets time pass, a minute at a time: the page sets its next timer only once it has rendered.
 * @param minutes How many minutes.
 */
async function pass(minutes: number): Promise<void> {
    for (let passed = 0; passed < minutes; passed++) {
        await act(() => vi.advanceTimersByTimeAsync(minute));
    }
}

beforeEach(() => {
    // The browser's clock is five minutes behind the server's: the page must follow the server's.
    vi.useFakeTimers({ shouldAdvanceTime: true, now: noon - 5 * minute });
});

afterEach(() => {
    vi.useRealTimers();
    window.localStorage.clear();
});

describe("a maintenance far ahead", () => {
    it("is told with its times and message, and can be hidden until it changes", async () => {
        const { user, unmount } = show("Announced", 10 * 60, { message: "Оновлюємо сервер." });

        expect(await banner()).toHaveTextContent(
            "Заплановано обслуговування кабінету: 22:00 – 23:30. У цей час кабінет працюватиме лише на читання.Оновлюємо сервер.",
        );
        await user.click(screen.getByRole("button", { name: "Сховати повідомлення" }));
        expect(screen.queryByRole("region")).not.toBeInTheDocument();
        unmount();

        // The same window stays hidden in this browser; one moved by an hour is news again.
        const again = show("Announced", 10 * 60);
        await waitFor(() => expect(again.queryClient.isFetching()).toBe(0));
        expect(screen.queryByRole("region")).not.toBeInTheDocument();
        again.unmount();
        show("Announced", 11 * 60);
        expect(await banner()).toHaveTextContent("23:00 – 28 грудня, 00:30");
    });
});

describe("the last hour", () => {
    it("counts whole minutes by the server's clock and cannot be hidden", async () => {
        show("Announced", 4.5, { mode: "Full" });

        expect(await banner()).toHaveTextContent(
            "Через 5 хв кабінет буде закрито на обслуговування. Збережіть роботу і завершіть підписання.",
        );
        expect(screen.queryByRole("button")).not.toBeInTheDocument();
        await pass(1);
        expect(await banner()).toHaveTextContent("Через 4 хв");
    });

    it("tells a screen reader only of the thresholds and of the start", async () => {
        show("Announced", 7.5);
        await banner();
        expect(screen.getByRole("status")).toBeEmptyDOMElement();

        await pass(1);
        expect(await banner()).toHaveTextContent("Через 7 хв кабінет перейде в режим лише читання. Збережіть роботу.");
        expect(screen.getByRole("status")).toBeEmptyDOMElement();

        await pass(2);
        expect(screen.getByRole("status")).toHaveTextContent("почнеться через 5 хвилин");
        await pass(1);
        expect(await banner()).toHaveTextContent("Через 4 хв");
        expect(screen.getByRole("status")).toHaveTextContent("почнеться через 5 хвилин");
        await pass(2);
        expect(screen.getByRole("status")).toHaveTextContent("почнеться через 2 хвилини");

        await pass(2);
        expect(screen.getByRole("status")).toHaveTextContent("Почалося обслуговування. Кабінет працює лише на читання");
        expect(await banner()).toHaveTextContent("Триває обслуговування: кабінет працює лише на читання орієнтовно до 13:37.");
    });
});

describe("a running maintenance", () => {
    it("apologizes without a time once its planned end passed", async () => {
        show("ReadOnly", -89);

        expect(await banner()).toHaveTextContent("орієнтовно до 12:01. Зміни зараз не зберігаються.");
        await pass(2);
        expect(await banner()).toHaveTextContent("Обслуговування триває довше, ніж планували. Вибачте за незручності.");
        expect(await banner()).not.toHaveTextContent("12:01");
    });

    it("says honestly who can work while the cabinet is closed", async () => {
        show("Full", -10);

        expect(await banner()).toHaveTextContent(
            "Кабінет на обслуговуванні орієнтовно до 13:20. Увійти можна, але працювати зараз можуть лише адміністратори платформи.",
        );
    });

    it("is left to the strip for whoever works in spite of it", async () => {
        const { queryClient } = show("Full", -10, {}, { bypass: true });

        await waitFor(() => expect(queryClient.isFetching()).toBe(0));
        expect(screen.queryByRole("region")).not.toBeInTheDocument();
    });
});
