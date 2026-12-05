import { fireEvent, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { renderPage } from "@/test/render";
import { Dialog } from "./Dialog";

describe("Dialog", () => {
    it("is named by its title and closes from the backdrop only when the press started there", () => {
        const onClose = vi.fn();
        renderPage(
            <Dialog open onClose={onClose} title="Причина повернення" description="Її побачить викладач.">
                <input aria-label="Причина" />
            </Dialog>,
        );
        const dialog = screen.getByRole("dialog", { name: "Причина повернення" });
        expect(dialog).toHaveAccessibleDescription("Її побачить викладач.");

        // Selecting text in the field and letting go over the backdrop keeps the form.
        fireEvent.pointerDown(screen.getByLabelText("Причина"));
        fireEvent.click(dialog);
        expect(onClose).not.toHaveBeenCalled();

        fireEvent.pointerDown(dialog);
        fireEvent.click(dialog);
        expect(onClose).toHaveBeenCalledTimes(1);
    });
});
