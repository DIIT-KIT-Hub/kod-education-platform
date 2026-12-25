import { fireEvent, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { renderPage } from "@/test/render";
import { Dialog } from "./Dialog";

describe("Dialog", () => {
    it("is named by its title and closes from the backdrop only when the press started there", async () => {
        const onClose = vi.fn();
        const { user } = renderPage(
            <Dialog open onClose={onClose} title="Причина повернення" description="Її побачить автор.">
                <input aria-label="Причина" />
            </Dialog>,
        );
        const dialog = screen.getByRole("dialog", { name: "Причина повернення" });
        expect(dialog).toHaveAccessibleDescription("Її побачить автор.");

        // Selecting text in the field and letting go over the backdrop keeps the form.
        await user.pointer([
            { keys: "[MouseLeft>]", target: screen.getByLabelText("Причина") },
            { keys: "[/MouseLeft]", target: dialog },
        ]);
        expect(onClose).not.toHaveBeenCalled();

        await user.click(dialog);
        expect(onClose).toHaveBeenCalledTimes(1);
    });

    it("tells of a closing by the browser itself, unless it is locked", () => {
        const onClose = vi.fn();
        const dialog = (locked: boolean) => (
            <Dialog open onClose={onClose} title="Підписання" locked={locked}>
                Текст
            </Dialog>
        );
        const locked = renderPage(dialog(true));
        screen.getByRole<HTMLDialogElement>("dialog").close();
        expect(screen.getByRole("dialog")).toHaveAttribute("open");
        expect(onClose).not.toHaveBeenCalled();
        locked.unmount();
        expect(onClose).not.toHaveBeenCalled();

        renderPage(dialog(false));
        screen.getByRole<HTMLDialogElement>("dialog").close();
        expect(onClose).toHaveBeenCalledTimes(1);
    });

    it("closes by Escape alone, not with a dialog opened from it or a file picker inside it", () => {
        const onClose = vi.fn();
        const onInnerClose = vi.fn();
        renderPage(
            <Dialog open onClose={onClose} title="Підписання">
                <input type="file" aria-label="Файл ключа" />
                <Dialog open onClose={onInnerClose} title="Файл" full>
                    Текст
                </Dialog>
            </Dialog>,
        );
        /** What a browser sends for Escape in a dialog (it does not bubble) and for a file picker closed without a choice (it does). */
        const cancel = (bubbles = false) => new Event("cancel", { bubbles, cancelable: true });

        fireEvent(screen.getByRole("dialog", { name: "Файл" }), cancel());
        expect(onInnerClose).toHaveBeenCalledTimes(1);
        fireEvent(screen.getByLabelText("Файл ключа"), cancel(true));
        expect(onClose).not.toHaveBeenCalled();

        fireEvent(screen.getByRole("dialog", { name: "Підписання" }), cancel());
        expect(onClose).toHaveBeenCalledTimes(1);
    });
});
