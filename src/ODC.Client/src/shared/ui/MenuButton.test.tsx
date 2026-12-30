import { fireEvent, screen } from "@testing-library/react";
import { Download, FileText } from "lucide-react";
import { describe, expect, it, vi } from "vitest";
import { renderPage } from "@/test/render";
import { MenuButton, type MenuAction } from "./MenuButton";

/** The actions of the tests. */
const actions: readonly MenuAction<"first" | "second" | "third">[] = [
    { value: "first", label: "Перша", hint: "Для початку", icon: FileText },
    { value: "second", label: "Друга", icon: FileText },
    { value: "third", label: "Третя", icon: FileText },
];

/**
 * Renders the button beside something else to press.
 * @returns The rendered page and what was chosen.
 */
function renderMenu() {
    const onChoose = vi.fn();
    const page = renderPage(
        <>
            <MenuButton label="Дії" menuLabel="Що зробити" icon={Download} actions={actions} onChoose={onChoose} />
            <button type="button">Поруч</button>
        </>,
    );
    return { ...page, onChoose };
}

describe("MenuButton", () => {
    it("opens its actions and runs the chosen one", async () => {
        const { user, onChoose } = renderMenu();
        const button = screen.getByRole("button", { name: "Дії" });
        expect(button).toHaveAttribute("aria-haspopup", "menu");
        expect(button).toHaveAttribute("aria-expanded", "false");
        expect(screen.queryByRole("menu")).not.toBeInTheDocument();

        await user.click(button);
        expect(button).toHaveAttribute("aria-expanded", "true");
        expect(screen.getByRole("menu", { name: "Що зробити" })).toBeInTheDocument();
        expect(screen.getByRole("menuitem", { name: /^Перша/ })).toHaveFocus();
        await user.click(screen.getByRole("menuitem", { name: "Друга" }));

        expect(onChoose).toHaveBeenCalledExactlyOnceWith("second");
        expect(screen.queryByRole("menu")).not.toBeInTheDocument();
        expect(button).toHaveFocus();
    });

    it("is driven by the keyboard, round and round", async () => {
        const { user, onChoose } = renderMenu();
        await user.tab();
        await user.keyboard("{ArrowDown}");
        expect(screen.getByRole("menuitem", { name: /^Перша/ })).toHaveFocus();

        await user.keyboard("{ArrowUp}");
        expect(screen.getByRole("menuitem", { name: "Третя" })).toHaveFocus();
        await user.keyboard("{ArrowDown}");
        expect(screen.getByRole("menuitem", { name: /^Перша/ })).toHaveFocus();
        await user.keyboard("{End}");
        expect(screen.getByRole("menuitem", { name: "Третя" })).toHaveFocus();
        await user.keyboard("{Home}{ArrowDown}{Enter}");

        expect(onChoose).toHaveBeenCalledExactlyOnceWith("second");
    });

    it("closes with Escape and gives the focus back", async () => {
        const { user, onChoose } = renderMenu();
        await user.click(screen.getByRole("button", { name: "Дії" }));
        await user.keyboard("{Escape}");

        expect(screen.queryByRole("menu")).not.toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Дії" })).toHaveFocus();
        expect(onChoose).not.toHaveBeenCalled();
    });

    it("closes with a press elsewhere", async () => {
        const { user } = renderMenu();
        await user.click(screen.getByRole("button", { name: "Дії" }));
        fireEvent.pointerDown(screen.getByRole("button", { name: "Поруч" }));

        expect(screen.queryByRole("menu")).not.toBeInTheDocument();
    });
});
