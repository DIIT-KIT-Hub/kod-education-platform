import { fireEvent, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createRef, useState } from "react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { Select, type SelectOption } from "./Select";

/** Fruits: a disabled option in the middle. */
const fruits: readonly SelectOption[] = [
    { value: "apple", label: "Apple" },
    { value: "apricot", label: "Apricot" },
    { value: "banana", label: "Banana" },
    { value: "blueberry", label: "Blueberry", disabled: true },
    { value: "cherry", label: "Cherry" },
    { value: "date", label: "Date" },
    { value: "elderberry", label: "Elderberry" },
    { value: "fig", label: "Fig" },
    { value: "grape", label: "Grape" },
    { value: "honeydew", label: "Honeydew" },
];

/** The first and the last option are unavailable. */
const fenced: readonly SelectOption[] = [
    { value: "a", label: "Alpha", disabled: true },
    { value: "b", label: "Beta" },
    { value: "c", label: "Gamma" },
    { value: "d", label: "Delta", disabled: true },
];

/** Options whose names share a first word. */
const wines: readonly SelectOption[] = [
    { value: "wine", label: "Red wine" },
    { value: "apple", label: "Red apple" },
    { value: "rye", label: "Rye" },
];

/**
 * A select that keeps its value.
 * @param props The options, the first value and the callbacks.
 * @param props.options The options.
 * @param props.initial The first value.
 * @param props.onChange Called with a chosen value.
 * @param props.onBlur Called when the control loses focus.
 * @returns The select.
 */
function Harness({
    options = fruits,
    initial = "",
    onChange,
    onBlur,
}: {
    readonly options?: readonly SelectOption[];
    readonly initial?: string;
    readonly onChange?: (value: string) => void;
    readonly onBlur?: () => void;
}) {
    const [value, setValue] = useState(initial);
    return (
        <Select
            aria-label="Плід"
            options={options}
            value={value}
            onBlur={onBlur}
            onChange={(next) => {
                setValue(next);
                onChange?.(next);
            }}
        />
    );
}

/**
 * The combobox of the harness.
 * @returns The button.
 */
function combobox(): HTMLElement {
    return screen.getByRole("combobox", { name: "Плід" });
}

/**
 * The text of the option the keyboard is on.
 * @returns The text, or null when nothing is active.
 */
function activeLabel(): string | null {
    const id = combobox().getAttribute("aria-activedescendant");
    return id ? (document.getElementById(id)?.textContent ?? null) : null;
}

afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
});

describe("Select keyboard", () => {
    it("opens with the arrow, Enter or Space and starts on the chosen option", async () => {
        const user = userEvent.setup();
        render(<Harness initial="cherry" />);

        await user.tab();
        expect(combobox()).toHaveAttribute("aria-expanded", "false");
        expect(combobox()).not.toHaveAttribute("aria-activedescendant");
        await user.keyboard("{ArrowDown}");
        expect(combobox()).toHaveAttribute("aria-expanded", "true");
        expect(activeLabel()).toBe("Cherry");

        await user.keyboard("{Escape}{Enter}");
        expect(activeLabel()).toBe("Cherry");
        await user.keyboard("{Escape} ");
        expect(combobox()).toHaveAttribute("aria-expanded", "true");
        await user.keyboard("{Escape}{ArrowUp}");
        expect(combobox()).toHaveAttribute("aria-expanded", "true");
    });

    it("moves up past a disabled option and chooses with Space", async () => {
        const onChange = vi.fn();
        const user = userEvent.setup();
        render(<Harness initial="cherry" onChange={onChange} />);

        await user.tab();
        await user.keyboard("{ArrowDown}{ArrowUp}");
        expect(activeLabel()).toBe("Banana");
        await user.keyboard(" ");

        expect(onChange).toHaveBeenCalledWith("banana");
        expect(combobox()).toHaveAttribute("aria-expanded", "false");
    });

    it("stays on the last option when there is nothing further", async () => {
        const user = userEvent.setup();
        render(<Harness initial="honeydew" />);

        await user.tab();
        await user.keyboard("{ArrowDown}{ArrowDown}");
        expect(activeLabel()).toBe("Honeydew");
        await user.keyboard("{Home}{ArrowUp}");
        expect(activeLabel()).toBe("Apple");
    });

    it("skips unavailable options at both ends with Home and End", async () => {
        const user = userEvent.setup();
        render(<Harness options={fenced} initial="c" />);

        await user.tab();
        await user.keyboard("{Enter}{Home}");
        expect(activeLabel()).toBe("Beta");
        await user.keyboard("{End}");
        expect(activeLabel()).toBe("Gamma");
    });

    it("jumps by pages", async () => {
        const user = userEvent.setup();
        render(<Harness initial="apple" />);

        await user.tab();
        await user.keyboard("{Enter}{PageDown}");
        expect(activeLabel()).toBe("Grape");
        await user.keyboard("{PageUp}");
        expect(activeLabel()).toBe("Apple");
    });

    it("closes with Alt and the up arrow, and with Tab, without choosing", async () => {
        const onChange = vi.fn();
        const onBlur = vi.fn();
        const user = userEvent.setup();
        render(<Harness onChange={onChange} onBlur={onBlur} />);

        await user.tab();
        await user.keyboard("{Enter}{ArrowDown}{Alt>}{ArrowUp}{/Alt}");
        expect(combobox()).toHaveAttribute("aria-expanded", "false");

        await user.keyboard("{Enter}");
        await user.tab();
        expect(combobox()).toHaveAttribute("aria-expanded", "false");
        expect(onBlur).toHaveBeenCalledTimes(1);
        expect(onChange).not.toHaveBeenCalled();
    });
});

describe("Select type-ahead", () => {
    it("finds an option by its first letters and skips a disabled one", async () => {
        const onChange = vi.fn();
        const user = userEvent.setup();
        render(<Harness onChange={onChange} />);

        await user.tab();
        await user.keyboard("{Enter}b");
        expect(activeLabel()).toBe("Banana");
        await user.keyboard("l");
        expect(activeLabel()).toBe("Banana");
        await user.keyboard("{Enter}");

        expect(onChange).toHaveBeenCalledWith("banana");
    });

    it("cycles through options of one letter when the typing pauses", async () => {
        vi.useFakeTimers({ shouldAdvanceTime: true });
        const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
        render(<Harness />);

        await user.tab();
        await user.keyboard("{Enter}a");
        expect(activeLabel()).toBe("Apricot");
        vi.advanceTimersByTime(800);
        await user.keyboard("a");
        expect(activeLabel()).toBe("Apple");
    });

    it("takes a space inside a name while the typing goes on", async () => {
        const onChange = vi.fn();
        const user = userEvent.setup();
        render(<Harness options={wines} onChange={onChange} />);

        await user.tab();
        await user.keyboard("{Enter}red w");
        expect(activeLabel()).toBe("Red wine");
        await user.keyboard("{Enter}");

        expect(onChange).toHaveBeenCalledWith("wine");
    });

    it("ignores letters pressed with Control", async () => {
        const user = userEvent.setup();
        render(<Harness initial="apple" />);

        await user.tab();
        await user.keyboard("{Enter}{Control>}b{/Control}");

        expect(activeLabel()).toBe("Apple");
    });
});

describe("Select pointer", () => {
    it("does not choose a disabled option and does not announce the option already chosen", async () => {
        const onChange = vi.fn();
        const user = userEvent.setup();
        render(<Harness initial="banana" onChange={onChange} />);

        await user.click(combobox());
        await user.click(screen.getByRole("option", { name: "Blueberry" }));
        expect(combobox()).toHaveAttribute("aria-expanded", "true");
        await user.click(screen.getByRole("option", { name: "Banana" }));

        expect(onChange).not.toHaveBeenCalled();
        expect(combobox()).toHaveAttribute("aria-expanded", "false");
    });

    it("follows the pointer with the active option and closes when the button is pressed again", async () => {
        const user = userEvent.setup();
        render(<Harness />);

        await user.click(combobox());
        await user.hover(screen.getByRole("option", { name: "Fig" }));
        expect(activeLabel()).toBe("Fig");
        await user.click(combobox());

        expect(combobox()).toHaveAttribute("aria-expanded", "false");
    });

    it("closes for a press outside, a scroll of the page and a resize, but not for a scroll of its own list", () => {
        render(<Harness />);
        const open = () => fireEvent.click(combobox());

        open();
        fireEvent.scroll(screen.getByRole("listbox"));
        expect(combobox()).toHaveAttribute("aria-expanded", "true");
        fireEvent.pointerDown(screen.getByRole("option", { name: "Fig" }));
        expect(combobox()).toHaveAttribute("aria-expanded", "true");

        fireEvent.pointerDown(document.body);
        expect(combobox()).toHaveAttribute("aria-expanded", "false");

        open();
        fireEvent.scroll(document.body);
        expect(combobox()).toHaveAttribute("aria-expanded", "false");

        open();
        fireEvent(window, new Event("resize"));
        expect(combobox()).toHaveAttribute("aria-expanded", "false");
    });

    it("indents the options of a tree and marks the unavailable ones", async () => {
        const user = userEvent.setup();
        render(
            <Select
                aria-label="Підрозділ"
                value=""
                onChange={vi.fn()}
                placeholder="Оберіть…"
                options={[
                    { value: "a", label: "Корінь", depth: 0 },
                    { value: "b", label: "Гілка", depth: 2 },
                ]}
            />,
        );

        await user.click(screen.getByRole("combobox", { name: "Підрозділ" }));

        expect(screen.getByRole("option", { name: "Корінь" })).not.toHaveAttribute("style");
        expect(screen.getByRole("option", { name: "Гілка" }).getAttribute("style")).toContain("padding-left: 2.95rem");
    });

    it("hands its button to a ref of either kind", () => {
        const object = createRef<HTMLButtonElement>();
        const callback = vi.fn();
        const { rerender } = render(<Select aria-label="А" value="" onChange={vi.fn()} options={fruits} ref={object} />);
        expect(object.current).toBe(screen.getByRole("combobox", { name: "А" }));

        rerender(<Select aria-label="А" value="" onChange={vi.fn()} options={fruits} ref={callback} />);
        expect(callback).toHaveBeenCalledWith(screen.getByRole("combobox", { name: "А" }));
    });

    it("opens the list above the button when there is no room below", async () => {
        const offsetHeight = Object.getOwnPropertyDescriptor(HTMLElement.prototype, "offsetHeight");
        Object.defineProperty(HTMLElement.prototype, "offsetHeight", { configurable: true, get: () => 200 });
        Object.defineProperty(document.documentElement, "clientHeight", { configurable: true, value: 600 });
        Object.defineProperty(document.documentElement, "clientWidth", { configurable: true, value: 800 });
        const rect = { top: 550, bottom: 580, left: 10, right: 110, width: 100, height: 30, x: 10, y: 550, toJSON: () => ({}) };
        vi.spyOn(HTMLElement.prototype, "getBoundingClientRect").mockReturnValue(rect);
        const user = userEvent.setup();
        try {
            render(<Harness />);
            await user.click(combobox());

            const list = screen.getByRole("listbox");
            expect(list.dataset.placement).toBe("top");
            // Held by its lower edge, 6 px above the button: a list that grows later grows upwards, not over the button.
            expect(list.style.top).toBe("auto");
            expect(list.style.bottom).toBe("56px");
            expect(list.style.minWidth).toBe("100px");
        } finally {
            if (offsetHeight) {
                Object.defineProperty(HTMLElement.prototype, "offsetHeight", offsetHeight);
            }

            Reflect.deleteProperty(document.documentElement, "clientHeight");
            Reflect.deleteProperty(document.documentElement, "clientWidth");
        }
    });
});
