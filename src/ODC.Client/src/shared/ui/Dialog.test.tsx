import { screen } from "@testing-library/react";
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
});
