import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Paperclip } from "lucide-react";
import { describe, expect, it, vi } from "vitest";
import { Button } from "./Button";

describe("Button", () => {
    it("is a switch when it is told whether it is pressed", () => {
        const { rerender } = render(
            <Button variant="secondary" icon={Paperclip} pressed={false}>
                Лише з додатками
            </Button>,
        );
        const button = screen.getByRole("button", { name: "Лише з додатками" });
        expect(button).toHaveAttribute("aria-pressed", "false");
        const icon = button.querySelector("svg")?.outerHTML;

        rerender(
            <Button variant="secondary" icon={Paperclip} pressed>
                Лише з додатками
            </Button>,
        );
        expect(button).toHaveAttribute("aria-pressed", "true");
        // Switched on, it says so without colour too: a check mark stands in place of its icon.
        expect(button.querySelector("svg")?.outerHTML).not.toBe(icon);
    });

    it("is an ordinary button otherwise", () => {
        render(<Button>Зберегти</Button>);

        expect(screen.getByRole("button", { name: "Зберегти" })).not.toHaveAttribute("aria-pressed");
    });

    it("keeps the focus and ignores presses while its action runs", async () => {
        const onClick = vi.fn();
        const user = userEvent.setup();
        const { rerender } = render(
            <Button busy onClick={onClick}>
                Зберегти
            </Button>,
        );
        const button = screen.getByRole("button", { name: "Зберегти" });
        button.focus();

        await user.click(button);
        await user.keyboard("{Enter}");
        expect(onClick).not.toHaveBeenCalled();
        expect(button).toHaveFocus();
        expect(button).toHaveAttribute("aria-disabled", "true");
        expect(button).toHaveAttribute("aria-busy", "true");
        expect(button).not.toBeDisabled();

        rerender(<Button onClick={onClick}>Зберегти</Button>);
        expect(button).not.toHaveAttribute("aria-disabled");
        await user.click(button);
        expect(onClick).toHaveBeenCalledTimes(1);
    });

    it("stays disabled when it is disabled, busy or not", () => {
        render(
            <Button busy disabled>
                Зберегти
            </Button>,
        );

        expect(screen.getByRole("button", { name: "Зберегти" })).toBeDisabled();
    });
});
