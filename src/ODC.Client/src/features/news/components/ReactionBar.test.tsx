import { fireEvent, screen, within } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { makeReactions } from "@/features/news/testing/helpers";
import { ReactionBar, type ReactionBarProps } from "./ReactionBar";

/**
 * Renders a reaction bar.
 * @param props Changed props.
 * @returns The rendered page and the reaction handler.
 */
function renderBar(props: Partial<ReactionBarProps> = {}) {
    const onReact = vi.fn<(kind: Schemas["ReactionKind"]) => Promise<void>>(() => Promise.resolve());
    const rendered = renderPage(<ReactionBar summary={makeReactions()} canReact onReact={onReact} {...props} />);
    return { ...rendered, onReact };
}

/**
 * Stands in for the layout nothing here makes: the picker's box, and the root's, which is as wide as the window.
 * @param left Where the picker begins, a function for one that moves.
 * @returns The spy.
 */
function layOut(left: () => number) {
    return vi.spyOn(HTMLElement.prototype, "getBoundingClientRect").mockImplementation(function box(this: HTMLElement) {
        const root = this === document.documentElement;
        const [x, width] = root ? [0, document.documentElement.clientWidth] : [left(), 36];
        return { left: x, right: x + width, top: 300, bottom: 336, width, height: 36, x, y: 300, toJSON: () => ({}) };
    });
}

/**
 * A bar whose reactions arrive after it is shown, as those of an article opened from the list do.
 * @returns The bar and a button that brings the reactions.
 */
function ArrivingReactions() {
    const [summary, setSummary] = useState(makeReactions());
    const arrived = makeReactions({
        counts: [
            { kind: "Like", count: 2 },
            { kind: "Love", count: 3 },
            { kind: "Sad", count: 1 },
        ],
    });
    return (
        <>
            <ReactionBar summary={summary} canReact onReact={() => Promise.resolve()} />
            <button type="button" onClick={() => setSummary(arrived)}>
                Надійшли
            </button>
        </>
    );
}

describe("ReactionBar", () => {
    it("shows a chip per emotion with its count and marks the user's own", () => {
        renderBar({
            summary: makeReactions({
                counts: [
                    { kind: "Like", count: 5 },
                    { kind: "Love", count: 2 },
                ],
                mine: "Love",
            }),
        });

        const like = screen.getByRole("button", { name: "Подобається: 5" });
        expect(like).toHaveAttribute("aria-pressed", "false");
        expect(like).toHaveTextContent("👍");
        expect(screen.getByRole("button", { name: "Любов: 2" })).toHaveAttribute("aria-pressed", "true");
        // The picker button has no text once there are chips.
        expect(screen.getByRole("button", { name: "Поставити реакцію" })).not.toHaveTextContent("Поставити реакцію");
    });

    it("names the picker when there are no reactions yet", () => {
        renderBar();

        expect(screen.getByRole("button", { name: "Поставити реакцію" })).toHaveTextContent("Поставити реакцію");
    });

    it("keeps the compact picker without text", () => {
        renderBar({ compact: true });

        expect(screen.getByRole("button", { name: "Поставити реакцію" })).not.toHaveTextContent("Поставити реакцію");
    });

    it("toggles an emotion by its chip", async () => {
        const { user, onReact } = renderBar({ summary: makeReactions({ counts: [{ kind: "Clap", count: 1 }], mine: "Clap" }) });

        await user.click(screen.getByRole("button", { name: "Оплески: 1" }));

        expect(onReact).toHaveBeenCalledWith("Clap");
    });

    it("picks any of the ten emotions from the menu", async () => {
        const { user, onReact } = renderBar({ summary: makeReactions({ counts: [{ kind: "Wow", count: 1 }], mine: "Wow" }) });

        const add = screen.getByRole("button", { name: "Поставити реакцію" });
        expect(add).toHaveAttribute("aria-expanded", "false");
        await user.click(add);
        expect(add).toHaveAttribute("aria-expanded", "true");

        const menu = screen.getByRole("menu");
        const options = within(menu).getAllByRole("menuitemradio");
        expect(options.map((option) => option.getAttribute("aria-label"))).toEqual([
            "Подобається",
            "Не подобається",
            "Любов",
            "Оплески",
            "Вітаю",
            "Смішно",
            "Вражає",
            "Сумнівно",
            "Сумно",
            "Обурює",
        ]);
        expect(within(menu).getByRole("menuitemradio", { name: "Вражає" })).toHaveAttribute("aria-checked", "true");

        await user.click(within(menu).getByRole("menuitemradio", { name: "Вітаю" }));

        expect(onReact).toHaveBeenCalledWith("Celebrate");
        expect(screen.queryByRole("menu")).not.toBeInTheDocument();
    });

    it("closes the menu with Escape, a second click or a click elsewhere", async () => {
        const { user } = renderBar();
        const add = screen.getByRole("button", { name: "Поставити реакцію" });

        await user.click(add);
        await user.keyboard("{Escape}");
        expect(screen.queryByRole("menu")).not.toBeInTheDocument();
        expect(add).toHaveFocus();

        await user.click(add);
        await user.click(add);
        expect(screen.queryByRole("menu")).not.toBeInTheDocument();

        await user.click(add);
        fireEvent.keyDown(screen.getByRole("menu"), { key: "a" });
        expect(screen.getByRole("menu")).toBeInTheDocument();
        await user.click(document.body);
        expect(screen.queryByRole("menu")).not.toBeInTheDocument();
    });

    it("moves the menu back into the window beside a button near its right edge", async () => {
        // Nothing is laid out here: the picker stands 60 px before the right edge of a 1024 px window, the menu is 414 px wide.
        const width = vi.spyOn(HTMLElement.prototype, "offsetWidth", "get").mockReturnValue(414);
        const viewport = vi.spyOn(document.documentElement, "clientWidth", "get").mockReturnValue(1024);
        const place = layOut(() => 964);
        try {
            const { user } = renderBar();
            await user.click(screen.getByRole("button", { name: "Поставити реакцію" }));
            // 1024 - 8 - (964 + 414)
            expect(screen.getByRole("menu").style.translate).toBe("-362px 0");

            // A wider window has room for it where it is.
            viewport.mockReturnValue(1600);
            fireEvent(window, new Event("resize"));
            expect(screen.getByRole("menu").style.translate).toBe("");
        } finally {
            width.mockRestore();
            place.mockRestore();
            viewport.mockRestore();
        }
    });

    it("places the open menu again when the reactions that arrive move its button", async () => {
        // The article opened from the list has no reactions yet: the button stands at the left edge, the menu fits.
        const width = vi.spyOn(HTMLElement.prototype, "offsetWidth", "get").mockReturnValue(212);
        const viewport = vi.spyOn(document.documentElement, "clientWidth", "get").mockReturnValue(320);
        let left = 16;
        const place = layOut(() => left);
        try {
            const { user } = renderPage(<ArrivingReactions />);
            await user.click(screen.getByRole("button", { name: "Поставити реакцію" }));
            expect(screen.getByRole("menu").style.translate).toBe("");

            // Three chips arrive before the button: it stands at 162 px now, and the menu would end at 374. (A click
            // without a pointer press: a press elsewhere closes the menu.)
            left = 162;
            fireEvent.click(screen.getByRole("button", { name: "Надійшли" }));
            // 320 - 8 - (162 + 212)
            expect(screen.getByRole("menu").style.translate).toBe("-62px 0");
        } finally {
            width.mockRestore();
            place.mockRestore();
            viewport.mockRestore();
        }
    });

    it("keeps the menu out of the room the page leaves for its scrollbar", async () => {
        // The root counts the scrollbar's room in its width (320), its box does not (305): the menu ends 8 px before it.
        const width = vi.spyOn(HTMLElement.prototype, "offsetWidth", "get").mockReturnValue(212);
        const viewport = vi.spyOn(document.documentElement, "clientWidth", "get").mockReturnValue(320);
        const place = vi.spyOn(HTMLElement.prototype, "getBoundingClientRect").mockImplementation(function box(this: HTMLElement) {
            const [x, wide] = this === document.documentElement ? [0, 305] : [167, 36];
            return { left: x, right: x + wide, top: 300, bottom: 336, width: wide, height: 36, x, y: 300, toJSON: () => ({}) };
        });
        try {
            const { user } = renderBar();
            await user.click(screen.getByRole("button", { name: "Поставити реакцію" }));
            // 305 - 8 - (167 + 212)
            expect(screen.getByRole("menu").style.translate).toBe("-82px 0");
        } finally {
            width.mockRestore();
            place.mockRestore();
            viewport.mockRestore();
        }
    });

    it("blocks the bar while a reaction is being saved", async () => {
        let finish = () => {};
        const onReact = vi.fn(
            () =>
                new Promise<void>((resolve) => {
                    finish = resolve;
                }),
        );
        const { user } = renderBar({ summary: makeReactions({ counts: [{ kind: "Sad", count: 1 }] }), onReact });

        await user.click(screen.getByRole("button", { name: "Сумно: 1" }));

        expect(screen.getByRole("button", { name: "Сумно: 1" })).toBeDisabled();
        expect(screen.getByRole("button", { name: "Поставити реакцію" })).toBeDisabled();
        finish();
        expect(await screen.findByRole("button", { name: "Сумно: 1" })).toBeEnabled();
    });

    it("shows the counts read-only when the user may not react", async () => {
        const { user, onReact } = renderBar({ canReact: false, summary: makeReactions({ counts: [{ kind: "Angry", count: 3 }] }) });

        expect(screen.getByRole("button", { name: "Обурює: 3" })).toBeDisabled();
        expect(screen.queryByRole("button", { name: "Поставити реакцію" })).not.toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Обурює: 3" }));
        expect(onReact).not.toHaveBeenCalled();
    });
});
