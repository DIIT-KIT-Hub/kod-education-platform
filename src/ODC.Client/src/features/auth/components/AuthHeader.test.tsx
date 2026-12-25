import { render, screen, within } from "@testing-library/react";
import { I18nProvider } from "@lingui/react";
import { KeyRound, ShieldCheck } from "lucide-react";
import type { ReactNode } from "react";
import { describe, expect, it } from "vitest";
import { i18n } from "@/shared/i18n/i18n";
import { AuthHeader } from "./AuthHeader";

/**
 * Renders an element with the translations.
 * @param element The element.
 * @returns The rendered result.
 */
function renderWithI18n(element: ReactNode) {
    return render(<I18nProvider i18n={i18n}>{element}</I18nProvider>);
}

/**
 * The decorative icons of the header: hidden from assistive technology, so only the markup shows them.
 * @returns The icons.
 */
function decorativeIcons() {
    return screen.getByRole("banner").querySelectorAll("svg[aria-hidden='true']");
}

describe("AuthHeader", () => {
    it("shows the heading and uses it as the document title", () => {
        renderWithI18n(<AuthHeader title="Вхід до кабінету" />);

        const heading = screen.getByRole("heading", { level: 1, name: "Вхід до кабінету" });
        expect(heading).toHaveAttribute("tabindex", "-1");
        expect(document.title).toBe("Вхід до кабінету · КОД");
    });

    it("takes the focus when the step has no field that took it", () => {
        renderWithI18n(<AuthHeader title="Збережіть резервні коди" />);

        expect(screen.getByRole("heading", { level: 1 })).toHaveFocus();
    });

    it("leaves the focus to the field of the step", () => {
        renderWithI18n(
            <>
                <AuthHeader title="Код з автентифікатора" />
                <input aria-label="Код" autoFocus />
            </>,
        );

        expect(screen.getByRole("textbox", { name: "Код" })).toHaveFocus();
    });

    it("prefers the page title for the document and shows the explanation", () => {
        renderWithI18n(<AuthHeader title="Код з автентифікатора" pageTitle="Підтвердження входу" text="Введіть код." />);

        expect(document.title).toBe("Підтвердження входу · КОД");
        expect(within(screen.getByRole("banner")).getByRole("paragraph")).toHaveTextContent("Введіть код.");
    });

    it("shows only the heading without an icon, a badge or a text", () => {
        renderWithI18n(<AuthHeader title="Заголовок" />);

        const header = screen.getByRole("banner");
        expect(header).toHaveTextContent(/^Заголовок$/);
        expect(within(header).queryByRole("paragraph")).not.toBeInTheDocument();
        expect(within(header).queryByRole("img")).not.toBeInTheDocument();
        expect(decorativeIcons()).toHaveLength(0);
    });

    it("shows the badge above the heading and a decorative icon", () => {
        renderWithI18n(<AuthHeader title="Заголовок" icon={KeyRound} badge="Крок 2" />);

        expect(screen.getByRole("banner")).toHaveTextContent(/^Крок 2Заголовок$/);
        expect(screen.getByRole("heading", { name: "Заголовок" })).toBeInTheDocument();
        expect(decorativeIcons()).toHaveLength(1);
    });

    it("shows the icon of a finished step in place of the icon", () => {
        renderWithI18n(<AuthHeader title="Заголовок" icon={KeyRound} doneIcon={ShieldCheck} />);

        const icons = decorativeIcons();
        expect(icons).toHaveLength(1);
        expect(icons[0]?.getAttribute("class")).toContain("shield");
    });
});
