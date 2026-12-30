import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { renderPage } from "@/test/render";
import { DocumentTextEditor, type DocumentTextEditorProps } from "./DocumentTextEditor";

/**
 * Shows the editor.
 * @param changes What differs from an empty text without a ready-made beginning.
 * @returns The page, the sheet one writes on and a reading of the newest text.
 */
function show(changes: Partial<DocumentTextEditorProps> = {}) {
    const onChange = vi.fn();
    const page = renderPage(
        <DocumentTextEditor initialHtml="" onChange={onChange} label="Текст документа" placeholder="Почніть писати" {...changes} />,
    );
    const sheet = screen.getByRole("textbox", { name: "Текст документа" });
    return { ...page, sheet, onChange, tool: (name: string) => screen.getByRole("button", { name }) };
}

describe("DocumentTextEditor", () => {
    it.each([
        ["Заголовок", "h1"],
        ["Підзаголовок", "h2"],
        ["Малий заголовок", "h3"],
        ["Маркований список", "ul"],
        ["Нумерований список", "ol"],
    ])("makes a line «%s» and shows the tool as pressed", async (name, tag) => {
        const { user, sheet, tool } = show({ initialHtml: "<p>Рядок</p>" });

        await user.click(sheet);
        await user.click(tool(name));

        await waitFor(() => expect(sheet.querySelector(tag)).toHaveTextContent("Рядок"));
        expect(tool(name)).toHaveAttribute("aria-pressed", "true");
    });

    it("turns a heading back into ordinary text", async () => {
        const { user, sheet, tool } = show({ initialHtml: "<h2>Рядок</h2>" });

        await user.click(sheet);
        expect(tool("Підзаголовок")).toHaveAttribute("aria-pressed", "true");
        await user.click(tool("Звичайний текст"));

        await waitFor(() => expect(sheet.querySelector("h2")).toBeNull());
        expect(sheet.querySelector("p")).toHaveTextContent("Рядок");
    });

    it.each([
        ["Жирний (Ctrl+B)", "strong"],
        ["Курсив (Ctrl+I)", "em"],
        ["Підкреслений (Ctrl+U)", "u"],
    ])("marks the chosen words with «%s»", async (name, tag) => {
        const { user, sheet, tool } = show({ initialHtml: "<p>Слова</p>" });

        await user.click(sheet);
        await user.keyboard("{Control>}a{/Control}");
        await user.click(tool(name));

        await waitFor(() => expect(sheet.querySelector(tag)).toHaveTextContent("Слова"));
    });

    it.each([
        ["За лівим краєм", "left"],
        ["За центром", "center"],
        ["За правим краєм", "right"],
        ["За шириною", "justify"],
    ])("places a paragraph «%s»", async (name, side) => {
        const { user, sheet, tool } = show({ initialHtml: "<p>Рядок</p>" });

        await user.click(sheet);
        await user.click(tool(name));

        await waitFor(() => expect(tool(name)).toHaveAttribute("aria-pressed", "true"));
        expect(sheet.querySelector("p")).toHaveStyle({ textAlign: side });
    });

    it("inserts a table, changes its rows and columns and takes it away", async () => {
        const { user, sheet, tool } = show();
        const rows = () => sheet.querySelectorAll("tr").length;
        const columns = () => sheet.querySelector("tr")?.children.length;
        expect(screen.queryByRole("button", { name: "Додати рядок" })).not.toBeInTheDocument();

        await user.click(sheet);
        await user.click(tool("Таблиця"));
        await waitFor(() => expect([rows(), columns()]).toEqual([3, 3]));

        await user.click(tool("Додати рядок"));
        await user.click(tool("Додати стовпець"));
        await waitFor(() => expect([rows(), columns()]).toEqual([4, 4]));
        await user.click(tool("Видалити рядок"));
        await user.click(tool("Видалити стовпець"));
        await waitFor(() => expect([rows(), columns()]).toEqual([3, 3]));

        await user.click(tool("Видалити таблицю"));
        await waitFor(() => expect(sheet.querySelector("table")).toBeNull());
        expect(screen.queryByRole("button", { name: "Додати рядок" })).not.toBeInTheDocument();
    });

    it("begins with the ready-made text of the type, which an undo takes back and a redo brings again", async () => {
        const { user, sheet, onChange, tool } = show({ starter: { typeName: "Наказ", html: "<p>НАКАЗУЮ:</p>" } });
        expect(screen.getByText("Є готовий початок для виду «Наказ»")).toBeInTheDocument();
        expect(tool("Скасувати (Ctrl+Z)")).toBeDisabled();

        await user.click(tool("Почати із заготовки"));
        expect(await within(sheet).findByText("НАКАЗУЮ:")).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Почати із заготовки" })).not.toBeInTheDocument();
        await waitFor(() => expect(onChange).toHaveBeenLastCalledWith(expect.stringContaining("НАКАЗУЮ:")));

        await user.click(tool("Скасувати (Ctrl+Z)"));
        await waitFor(() => expect(sheet).not.toHaveTextContent("НАКАЗУЮ:"));
        await user.click(tool("Повторити (Ctrl+Shift+Z)"));
        expect(await within(sheet).findByText("НАКАЗУЮ:")).toBeInTheDocument();
    });

    it("counts the characters and tells an emptied text as an empty one", async () => {
        const { user, sheet, onChange } = show({ initialHtml: "<p>Рядок</p>" });
        expect(screen.getByText(/^5 \//)).toBeInTheDocument();

        await user.click(sheet);
        await user.keyboard("{Control>}a{/Control}{Backspace}");

        await waitFor(() => expect(onChange).toHaveBeenLastCalledWith(""));
        expect(screen.getByText(/^0 \//)).toBeInTheDocument();
    });
});
