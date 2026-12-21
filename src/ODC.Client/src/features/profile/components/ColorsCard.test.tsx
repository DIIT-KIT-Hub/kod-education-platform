import { act, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { previewColors, showColors } from "@/shared/lib/interfaceColors";
import { setTheme } from "@/shared/lib/preferences";
import { makeAuthContext, makeUser, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { ColorsCard } from "./ColorsCard";

const ocean = { accent: "#0b5cad", background: "#eaf2fb", surface: "#ffffff", text: "#0b1f33" };

/**
 * Renders the card for a person with colours of their own.
 * @param colors The saved colours.
 * @returns The rendered page.
 */
function renderCard(colors: Schemas["InterfaceColorsDto"] = { light: null, dark: null }) {
    showColors(colors);
    return renderPage(<ColorsCard />, { user: makeUser({ colors }) });
}

/**
 * The accent the page shows.
 * @returns The colour, empty for the cabinet's own.
 */
function accent(): string {
    return document.documentElement.style.getPropertyValue("--ds-color-primary");
}

/**
 * The folding panel of the person's own colours.
 * @returns The details element.
 */
function panel(): HTMLDetailsElement {
    return screen.getByText("Власні кольори").closest("details") as HTMLDetailsElement;
}

beforeEach(() => setTheme("light"));

afterEach(() => {
    previewColors("light", null);
    showColors({ light: null, dark: null });
    window.localStorage.clear();
    document.documentElement.removeAttribute("data-theme");
});

describe("ColorsCard", () => {
    it("shows a ready set at once and saves it for the theme in use, leaving the other one", async () => {
        const dark = { accent: "#e0bd7a", background: "#14110a", surface: "#211c12", text: "#f5eedf" };
        const calls = mockApi("put", "/api/v1/profile/colors", 204);
        mockApi("get", "/api/v1/auth/context", makeAuthContext(makeUser({ colors: { light: ocean, dark } })));
        const { user } = renderCard({ light: null, dark });
        expect(screen.getByRole("button", { name: "Стандартні" })).toHaveAttribute("aria-pressed", "true");
        expect(screen.getByRole("button", { name: "Зберегти кольори" })).toBeDisabled();

        await user.click(screen.getByRole("button", { name: "Океан" }));
        expect(screen.getByLabelText("Основний колір")).toHaveValue("#0b5cad");
        expect(accent()).toBe("#0b5cad");

        await user.click(screen.getByRole("button", { name: "Зберегти кольори" }));
        expect(await screen.findByText("Кольори збережено")).toBeInTheDocument();
        expect(calls[0]?.body).toEqual({ light: ocean, dark });
        expect(calls[0]?.headers.get("X-CSRF-TOKEN")).toBeTruthy();
        expect(screen.getByRole("button", { name: "Океан" })).toHaveAttribute("aria-pressed", "true");
        expect(screen.getByRole("button", { name: "Зберегти кольори" })).toBeDisabled();
        expect(accent()).toBe("#0b5cad");
    });

    it("folds the four colours while a ready set is in use and unfolds them for a palette of one's own", async () => {
        const { user, unmount } = renderCard({ light: ocean, dark: null });
        expect(panel()).not.toHaveAttribute("open");
        await user.click(screen.getByRole("button", { name: "Ліс" }));
        expect(panel()).not.toHaveAttribute("open");

        fireEvent.change(screen.getByLabelText("Палітра: Тло сторінки"), { target: { value: "#fff3df" } });
        expect(panel()).toHaveAttribute("open");
        unmount();

        renderCard({ light: { ...ocean, accent: "#1f6b3a" }, dark: null });
        expect(panel()).toHaveAttribute("open");
    });

    it("takes a colour from the palette or typed, with or without its #", async () => {
        const calls = mockApi("put", "/api/v1/profile/colors", 204);
        mockApi("get", "/api/v1/auth/context", makeAuthContext());
        const { user } = renderCard();

        fireEvent.change(screen.getByLabelText("Палітра: Тло сторінки"), { target: { value: "#fff3df" } });
        expect(screen.getByLabelText("Тло сторінки")).toHaveValue("#fff3df");

        const field = screen.getByLabelText("Основний колір");
        await user.clear(field);
        await user.type(field, "1f6feb");
        expect(field).toHaveValue("#1f6feb");
        expect(accent()).toBe("#1f6feb");

        await user.type(field, "{Enter}");
        await waitFor(() =>
            expect(calls[0]?.body).toEqual({
                light: { accent: "#1f6feb", background: "#fff3df", surface: "#ffffff", text: "#000000" },
                dark: null,
            }),
        );
    });

    it("explains a code that is no colour and neither shows nor saves it", async () => {
        const calls = mockApi("put", "/api/v1/profile/colors", 204);
        const { user } = renderCard({ light: ocean, dark: null });
        const field = screen.getByLabelText("Основний колір");

        await user.clear(field);
        await user.type(field, "#12");
        expect(screen.getByText("Вкажіть колір у форматі #RRGGBB, наприклад #1f6feb.")).toBeInTheDocument();
        expect(field).toBeInvalid();
        // Said on the panel too, for whoever folds it.
        expect(screen.getByText("Один із кольорів записано з помилкою")).toBeInTheDocument();
        expect(accent()).toBe("#0b5cad");
        expect(screen.getByRole("button", { name: "Зберегти кольори" })).toBeDisabled();
        await user.type(field, "{Enter}");
        expect(calls).toHaveLength(0);
    });

    it("shows colours hard to see at once, warns about them only on saving and keeps them once agreed", async () => {
        const calls = mockApi("put", "/api/v1/profile/colors", 204);
        mockApi("get", "/api/v1/auth/context", makeAuthContext());
        const { user } = renderCard({ light: ocean, dark: null });
        const field = screen.getByLabelText("Основний колір");
        await user.clear(field);
        await user.type(field, "#ffffff");
        const text = screen.getByLabelText("Колір тексту");
        await user.clear(text);
        await user.type(text, "#dddddd");

        // Nothing blocks the choice: it is on the page, the button works and no warning shows before the save.
        expect(accent()).toBe("#ffffff");
        expect(screen.queryByText("Кнопки цього кольору погано видно на тлі. Оберіть контрастніший.")).not.toBeInTheDocument();
        expect(field).toBeValid();
        const button = screen.getByRole("button", { name: "Зберегти кольори" });
        expect(button).toBeEnabled();

        // The save shows the warnings under their fields, in a panel folded meanwhile too, and asks first; cancelling keeps
        // the colours unsaved.
        panel().open = false;
        await user.click(button);
        const question = (await screen.findByRole("heading", { name: "Зберегти кольори з попередженнями?" })).closest("dialog");
        expect(screen.getByText("Кнопки цього кольору погано видно на тлі. Оберіть контрастніший.")).toBeInTheDocument();
        expect(screen.getByText("Текст цього кольору погано видно на тлі. Оберіть контрастніший.")).toBeInTheDocument();
        expect(panel()).toHaveAttribute("open");
        await user.click(within(question as HTMLElement).getByRole("button", { name: "Скасувати" }));
        expect(calls).toHaveLength(0);
        expect(screen.getByText("Кнопки цього кольору погано видно на тлі. Оберіть контрастніший.")).toBeInTheDocument();

        // Agreeing keeps them.
        await user.click(button);
        await user.click(await screen.findByRole("button", { name: "Зберегти все одно" }));
        expect(await screen.findByText("Кольори збережено")).toBeInTheDocument();
        expect(calls[0]?.body).toEqual({ light: { ...ocean, accent: "#ffffff", text: "#dddddd" }, dark: null });
    });

    it("gives unsaved colours up with the button and when the page is left", async () => {
        const { user, unmount } = renderCard({ light: ocean, dark: null });
        await user.click(screen.getByRole("button", { name: "Ліс" }));
        expect(accent()).toBe("#1f6b3a");
        await user.click(screen.getByRole("button", { name: "Скасувати" }));
        expect(accent()).toBe("#0b5cad");
        expect(screen.queryByRole("button", { name: "Скасувати" })).not.toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: "Пісок" }));
        expect(accent()).toBe("#7a5a1e");
        unmount();
        expect(accent()).toBe("#0b5cad");
    });

    it("keeps the unsaved colours of each theme while the other one is in use", async () => {
        const { user } = renderCard();
        expect(screen.getByText("Для світлої теми")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Океан" }));

        act(() => setTheme("dark"));
        expect(await screen.findByText("Для темної теми")).toBeInTheDocument();
        expect(screen.getByLabelText("Тло сторінки")).toHaveValue("#000000");
        expect(accent()).toBe("");

        act(() => setTheme("light"));
        expect(await screen.findByText("Для світлої теми")).toBeInTheDocument();
        expect(screen.getByLabelText("Основний колір")).toHaveValue("#0b5cad");
        expect(accent()).toBe("#0b5cad");
    });

    it("saves the cabinet's own colours as no choice", async () => {
        const calls = mockApi("put", "/api/v1/profile/colors", 204);
        mockApi("get", "/api/v1/auth/context", makeAuthContext());
        const { user } = renderCard({ light: ocean, dark: null });
        await user.click(screen.getByRole("button", { name: "Стандартні" }));
        await user.click(screen.getByRole("button", { name: "Зберегти кольори" }));
        await waitFor(() => expect(calls[0]?.body).toEqual({ light: null, dark: null }));
        await waitFor(() => expect(accent()).toBe(""));
    });

    it("reports a refused save and keeps the choice", async () => {
        mockApi("put", "/api/v1/profile/colors", () => problem(400, "validation", "Вкажіть колір."));
        const { user } = renderCard();
        await user.click(screen.getByRole("button", { name: "Лаванда" }));
        await user.click(screen.getByRole("button", { name: "Зберегти кольори" }));
        expect(await screen.findByText("Вкажіть колір.")).toBeInTheDocument();
        expect(screen.getByLabelText("Основний колір")).toHaveValue("#6a3fb5");
        expect(screen.getByRole("button", { name: "Зберегти кольори" })).toBeEnabled();
    });
});
