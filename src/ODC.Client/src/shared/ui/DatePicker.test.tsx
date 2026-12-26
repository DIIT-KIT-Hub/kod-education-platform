import { act, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import { renderPage } from "@/test/render";
import { DatePicker, fromIsoDate, parseTypedDate, toIsoDate } from "./DatePicker";

/**
 * Props of {@link Harness}.
 */
interface HarnessProps {
    /** The first value. */
    readonly initial?: string;
    /** The earliest date. */
    readonly min?: string;
    /** The latest date. */
    readonly max?: string;
}

/**
 * A form that keeps the picker's value, shows it and can change it from outside.
 * @param props The props.
 * @returns The form.
 */
function Harness({ initial = "", min, max }: HarnessProps) {
    const [value, setValue] = useState(initial);
    return (
        <>
            <DatePicker aria-label="Дата" value={value} onChange={setValue} min={min} max={max} />
            <button type="button" onClick={() => setValue("2026-01-15")}>
                Інша дата
            </button>
            <output aria-label="Значення">{value}</output>
        </>
    );
}

/**
 * Renders the picker in its form.
 * @param props The props of the form.
 * @returns The page.
 */
function renderPicker(props: HarnessProps = {}) {
    return renderPage(<Harness {...props} />);
}

/**
 * The value the form holds.
 * @returns The ISO date or an empty string.
 */
function value(): string {
    return screen.getByRole("status", { name: "Значення" }).textContent ?? "";
}

/**
 * Opens the calendar with its button.
 * @param page The rendered page.
 * @returns The calendar.
 */
async function openCalendar(page: ReturnType<typeof renderPicker>): Promise<HTMLElement> {
    await page.user.click(screen.getByRole("button", { name: "Оберіть дату" }));
    return screen.getByRole("dialog");
}

/**
 * The day that has the keyboard focus in the calendar.
 * @param calendar The calendar.
 * @returns The day's accessible name.
 */
function focusedDay(calendar: HTMLElement): string {
    return calendar.querySelector("[tabindex='0']")?.getAttribute("aria-label") ?? "";
}

describe("DatePicker", () => {
    it("takes a typed date in any form, shows it day first and refuses what is no date or out of range", async () => {
        const page = renderPicker({ max: "2026-12-31" });
        const field = screen.getByRole("textbox", { name: "Дата" });
        expect(field).toHaveAttribute("placeholder", "дд.мм.рррр");

        await page.user.type(field, "5-3-26{Enter}");
        expect(value()).toBe("2026-03-05");
        expect(field).toHaveValue("05.03.2026");

        await page.user.clear(field);
        await page.user.type(field, "31.02.2026{Enter}");
        expect(field).toHaveValue("05.03.2026");
        // The frame of the field shakes: it holds the text and the button of the calendar.
        expect(field.closest("[data-rejected]")).not.toBeNull();

        await page.user.clear(field);
        await page.user.type(field, "01.01.2027");
        fireEvent.blur(field);
        expect(value()).toBe("2026-03-05");

        await page.user.clear(field);
        fireEvent.blur(field);
        expect(value()).toBe("");

        await page.user.click(screen.getByRole("button", { name: "Інша дата" }));
        expect(field).toHaveValue("15.01.2026");
    });

    it("picks a day, today or nothing in the calendar and turns its months and years", async () => {
        const page = renderPicker({ initial: "2026-03-05" });
        let calendar = await openCalendar(page);

        expect(within(calendar).getByText("Березень 2026")).toBeInTheDocument();
        expect(within(calendar).getAllByRole("columnheader")).toHaveLength(7);
        expect(within(calendar).getAllByRole("gridcell")).toHaveLength(42);
        expect(within(calendar).getByRole("gridcell", { selected: true })).toHaveTextContent("5");

        await page.user.click(within(calendar).getByRole("button", { name: "Наступний місяць" }));
        expect(within(calendar).getByText("Квітень 2026")).toBeInTheDocument();
        await page.user.click(within(calendar).getByRole("button", { name: "Наступний рік" }));
        expect(within(calendar).getByText("Квітень 2027")).toBeInTheDocument();
        await page.user.click(within(calendar).getByRole("button", { name: "Попередній рік" }));
        await page.user.click(within(calendar).getByRole("button", { name: "Попередній місяць" }));
        await page.user.click(within(calendar).getByRole("button", { name: "Попередній місяць" }));
        expect(within(calendar).getByText("Лютий 2026")).toBeInTheDocument();

        await page.user.click(within(calendar).getByRole("gridcell", { name: /^20 лютого 2026/ }));
        expect(value()).toBe("2026-02-20");
        expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Оберіть дату" })).toHaveFocus();

        calendar = await openCalendar(page);
        await page.user.click(within(calendar).getByRole("button", { name: "Сьогодні" }));
        expect(value()).toBe(toIsoDate(new Date()));

        calendar = await openCalendar(page);
        await page.user.click(within(calendar).getByRole("button", { name: "Очистити" }));
        expect(value()).toBe("");
        expect(screen.getByRole("textbox", { name: "Дата" })).toHaveValue("");
    });

    it("moves through the days with the keyboard and closes on Escape", async () => {
        const page = renderPicker({ initial: "2026-03-05" });
        const field = screen.getByRole("textbox", { name: "Дата" });

        // Alt+Down opens the calendar from the field; the grid is drawn again when the month turns.
        field.focus();
        await page.user.keyboard("{Alt>}{ArrowDown}{/Alt}");
        const calendar = screen.getByRole("dialog");
        expect(focusedDay(calendar)).toMatch(/^5 березня 2026/);

        fireEvent.keyDown(within(calendar).getByRole("grid"), { key: "ArrowRight" });
        expect(focusedDay(calendar)).toMatch(/^6 березня 2026/);
        fireEvent.keyDown(within(calendar).getByRole("grid"), { key: "ArrowDown" });
        expect(focusedDay(calendar)).toMatch(/^13 березня 2026/);
        fireEvent.keyDown(within(calendar).getByRole("grid"), { key: "ArrowUp" });
        fireEvent.keyDown(within(calendar).getByRole("grid"), { key: "ArrowLeft" });
        expect(focusedDay(calendar)).toMatch(/^5 березня 2026/);
        // 5 March 2026 is a Thursday: the week runs from Monday 2 to Sunday 8.
        fireEvent.keyDown(within(calendar).getByRole("grid"), { key: "Home" });
        expect(focusedDay(calendar)).toMatch(/^2 березня 2026/);
        fireEvent.keyDown(within(calendar).getByRole("grid"), { key: "End" });
        expect(focusedDay(calendar)).toMatch(/^8 березня 2026/);
        fireEvent.keyDown(within(calendar).getByRole("grid"), { key: "PageDown" });
        expect(focusedDay(calendar)).toMatch(/^8 квітня 2026/);
        fireEvent.keyDown(within(calendar).getByRole("grid"), { key: "PageUp", shiftKey: true });
        expect(focusedDay(calendar)).toMatch(/^8 квітня 2025/);
        expect(within(calendar).getByText("Квітень 2025")).toBeInTheDocument();
        fireEvent.keyDown(within(calendar).getByRole("grid"), { key: "Tab" });

        fireEvent.keyDown(calendar, { key: "Escape" });
        expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Оберіть дату" })).toHaveFocus();
        expect(value()).toBe("2026-03-05");
    });

    it("keeps days out of range from being picked, follows its field and closes when the page is used elsewhere", async () => {
        const page = renderPicker({ initial: "2026-03-05", min: "2026-03-04", max: "2026-03-20" });
        let calendar = await openCalendar(page);

        expect(within(calendar).getByRole("gridcell", { name: /^3 березня 2026/ })).toHaveAttribute("aria-disabled", "true");
        expect(within(calendar).getByRole("gridcell", { name: /^21 березня 2026/ })).toHaveAttribute("aria-disabled", "true");
        expect(within(calendar).getByRole("gridcell", { name: /^4 березня 2026/ })).not.toHaveAttribute("aria-disabled");
        await page.user.click(within(calendar).getByRole("gridcell", { name: /^3 березня 2026/ }));
        expect(value()).toBe("2026-03-05");

        fireEvent.pointerDown(document.body);
        expect(screen.queryByRole("dialog")).not.toBeInTheDocument();

        // A scrolled page or a resized window moves the calendar with its field instead of closing it.
        calendar = await openCalendar(page);
        fireEvent.scroll(document);
        fireEvent(window, new Event("resize"));
        await new Promise((resolve) => requestAnimationFrame(resolve));
        expect(calendar).toBeInTheDocument();

        // The field scrolled out of the window: a calendar of a field nobody sees is closed.
        const frame = screen.getByRole("textbox", { name: "Дата" }).parentElement as HTMLElement;
        const gone = vi.spyOn(frame, "getBoundingClientRect").mockReturnValue(new DOMRect(0, -80, 200, 48));
        fireEvent.scroll(document);
        await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
        gone.mockRestore();

        // The button toggles the calendar.
        await openCalendar(page);
        await page.user.click(screen.getByRole("button", { name: "Оберіть дату" }));
        expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    });
});

describe("DatePicker focus", () => {
    it("lets the arrows start from a day out of range and closes when the focus goes on", async () => {
        const page = renderPicker({ initial: "2026-03-01", min: "2026-03-03" });
        const calendar = await openCalendar(page);
        expect(within(calendar).getAllByRole("row")).toHaveLength(7);
        expect(within(calendar).getByRole("gridcell", { name: /^1 березня 2026/ })).toHaveFocus();

        await page.user.keyboard("{ArrowRight}{ArrowRight}");
        expect(within(calendar).getByRole("gridcell", { name: /^3 березня 2026/ })).toHaveFocus();

        act(() => screen.getByRole("button", { name: "Інша дата" }).focus());
        expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    });
});

describe("parseTypedDate", () => {
    it("reads day, month and year with any separator", () => {
        expect(toIsoDate(parseTypedDate("25.10.2026") as Date)).toBe("2026-10-25");
        expect(toIsoDate(parseTypedDate("25/10/2026") as Date)).toBe("2026-10-25");
        expect(toIsoDate(parseTypedDate(" 5-3-26 ") as Date)).toBe("2026-03-05");
    });

    it("reads eight digits in a row and ISO dates", () => {
        expect(toIsoDate(parseTypedDate("25102026") as Date)).toBe("2026-10-25");
        expect(toIsoDate(parseTypedDate("2026-10-25") as Date)).toBe("2026-10-25");
    });

    it("rejects impossible days and other text", () => {
        expect(parseTypedDate("31.02.2026")).toBeNull();
        expect(parseTypedDate("завтра")).toBeNull();
        expect(parseTypedDate("10.2026")).toBeNull();
    });
});

describe("fromIsoDate", () => {
    it("parses only real calendar days", () => {
        expect(fromIsoDate("2024-02-29")?.getDate()).toBe(29);
        expect(fromIsoDate("2026-02-29")).toBeNull();
        expect(fromIsoDate("")).toBeNull();
    });
});
