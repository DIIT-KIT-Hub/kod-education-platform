import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { Disclosure } from "./Disclosure";

describe("Disclosure", () => {
    it("keeps its content folded until the row is pressed, and folds it again", async () => {
        const user = userEvent.setup();
        render(
            <Disclosure title="Що таке сертифікат?" hint="Коротко" count={3}>
                Електронний документ
            </Disclosure>,
        );

        const panel = screen.getByText("Електронний документ").closest("details");
        expect(panel).not.toHaveAttribute("open");
        expect(screen.getByText("Коротко")).toBeInTheDocument();
        expect(screen.getByText("3")).toBeInTheDocument();

        await user.click(screen.getByText("Що таке сертифікат?"));
        expect(panel).toHaveAttribute("open");

        await user.click(screen.getByText("Що таке сертифікат?"));
        expect(panel).not.toHaveAttribute("open");
    });

    it("unfolds by itself when something inside needs attention, and may be folded again", async () => {
        const user = userEvent.setup();
        const view = render(<Disclosure title="Додаткові параметри">Рівень підпису</Disclosure>);
        const panel = screen.getByText("Рівень підпису").closest("details");
        expect(panel).not.toHaveAttribute("open");

        view.rerender(
            <Disclosure title="Додаткові параметри" open>
                Рівень підпису
            </Disclosure>,
        );
        expect(panel).toHaveAttribute("open");

        await user.click(screen.getByText("Додаткові параметри"));
        expect(panel).not.toHaveAttribute("open");
    });
});
