import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { json, mockApi, problem } from "@/test/server";
import { RichTextEditor } from "./RichTextEditor";

// The browser's image decoding is not part of these tests: a photo is "shrunk" to itself.
vi.mock("@/shared/lib/image", () => ({
    imageAccept: "image/jpeg,image/png,image/webp,image/avif,image/gif",
    /**
     * Stands in for the shrinking of large photos.
     * @param file The photo.
     * @returns The same photo.
     */
    shrinkImage: (file: File) => Promise.resolve(file),
}));

/** What the editor reported, oldest first. */
let changes: string[] = [];
/** The upload counts the editor reported, oldest first. */
let uploads: number[] = [];

beforeEach(() => {
    changes = [];
    uploads = [];
});

afterEach(() => {
    vi.restoreAllMocks();
});

/**
 * A stored image as the server answers an upload.
 * @param name The name that makes the addresses unique.
 * @returns The media.
 */
function media(name: string): Schemas["MediaDto"] {
    return { id: `id-${name}`, url: `/media/${name}`, thumbnailUrl: `/media/${name}/thumb`, width: 800, height: 600, size: 1000 };
}

/**
 * Renders the editor.
 * @param initialHtml The starting HTML.
 * @returns The page.
 */
function renderEditor(initialHtml = "") {
    return renderPage(
        <RichTextEditor
            initialHtml={initialHtml}
            label="Текст новини"
            placeholder="Почніть писати"
            onChange={(html) => changes.push(html)}
            onUploadingChange={(count) => uploads.push(count)}
        />,
    );
}

/**
 * The editable element.
 * @returns The text box.
 */
function editor(): HTMLElement {
    return screen.getByRole("textbox", { name: "Текст новини" });
}

/**
 * The hidden file input of the editor.
 * @returns The input.
 */
function fileInput(): HTMLInputElement {
    return document.querySelector('input[type="file"]') as HTMLInputElement;
}

/**
 * A toolbar button.
 * @param name Its name.
 * @returns The button.
 */
function tool(name: string): HTMLElement {
    return screen.getByRole("button", { name });
}

/**
 * Types a text into the editor and selects all of it.
 * @param page The rendered page.
 * @param text The text.
 */
async function typeAndSelect(page: ReturnType<typeof renderEditor>, text: string): Promise<void> {
    await page.user.click(editor());
    await page.user.keyboard(text);
    await page.user.keyboard("{Control>}a{/Control}");
}

/**
 * An image file.
 * @param name The file name.
 * @returns The file.
 */
function image(name = "photo.png"): File {
    return new File(["png"], name, { type: "image/png" });
}

describe("RichTextEditor", () => {
    it("reports its HTML and an empty string when emptied", async () => {
        const page = renderEditor();

        await page.user.click(editor());
        await page.user.keyboard("Привіт");
        await waitFor(() => expect(changes.at(-1)).toContain("Привіт"));
        await page.user.keyboard("{Control>}a{/Control}{Backspace}");

        await waitFor(() => expect(changes.at(-1)).toBe(""));
    });

    it("starts from the given HTML", () => {
        renderEditor("<p>Було</p>");

        expect(editor()).toHaveTextContent("Було");
    });

    it("counts the characters", async () => {
        const page = renderEditor();
        expect(screen.getByText(/^0 \/ 50\s?000 символів$/)).toBeInTheDocument();

        await page.user.click(editor());
        await page.user.keyboard("Hello");

        expect(await screen.findByText(/^5 \/ 50\s?000 символів$/)).toBeInTheDocument();
    });

    it("sets paragraph and heading levels", async () => {
        const page = renderEditor();

        await page.user.click(editor());
        await page.user.keyboard("Назва");
        await page.user.click(tool("Заголовок"));
        await waitFor(() => expect(changes.at(-1)).toContain("<h2"));
        expect(tool("Заголовок")).toHaveAttribute("aria-pressed", "true");

        await page.user.click(tool("Звичайний текст"));
        await waitFor(() => expect(changes.at(-1)).toMatch(/^<p[ >]/));

        await page.user.click(tool("Підзаголовок"));
        await waitFor(() => expect(changes.at(-1)).toContain("<h3"));
        await page.user.click(tool("Звичайний текст"));
        await page.user.click(tool("Малий заголовок"));
        await waitFor(() => expect(changes.at(-1)).toContain("<h4"));
    });

    it.each([
        ["Жирний (Ctrl+B)", "<strong>"],
        ["Курсив (Ctrl+I)", "<em>"],
        ["Підкреслений (Ctrl+U)", "<u>"],
        ["Закреслений", "<s>"],
        ["Код", "<code>"],
    ])("applies the mark %s to the selection", async (name, markup) => {
        const page = renderEditor();

        await typeAndSelect(page, "Текст");
        await page.user.click(tool(name));

        await waitFor(() => expect(changes.at(-1)).toContain(markup));
        expect(tool(name)).toHaveAttribute("aria-pressed", "true");
    });

    it.each([
        ["Маркований список", "<ul>"],
        ["Нумерований список", "<ol>"],
        ["Цитата", "<blockquote>"],
    ])("wraps the paragraph with %s", async (name, markup) => {
        const page = renderEditor();

        await page.user.click(editor());
        await page.user.keyboard("Пункт");
        await page.user.click(tool(name));

        await waitFor(() => expect(changes.at(-1)).toContain(markup));
        expect(tool(name)).toHaveAttribute("aria-pressed", "true");
    });

    it("inserts a divider", async () => {
        const page = renderEditor();

        await page.user.click(editor());
        await page.user.keyboard("Над");
        await page.user.click(tool("Розділювач"));

        await waitFor(() => expect(changes.at(-1)).toContain("<hr"));
    });

    it.each([
        ["За центром", "text-align: center"],
        ["За правим краєм", "text-align: right"],
    ])("aligns the paragraph: %s", async (name, style) => {
        const page = renderEditor();

        await page.user.click(editor());
        await page.user.keyboard("Рядок");
        await page.user.click(tool(name));

        await waitFor(() => expect(changes.at(-1)).toContain(style));
        expect(tool(name)).toHaveAttribute("aria-pressed", "true");
    });

    it("links the selection and completes an address without a scheme", async () => {
        const page = renderEditor();

        await typeAndSelect(page, "сайт");
        await page.user.click(tool("Посилання"));
        await page.user.type(screen.getByRole("textbox", { name: "Адреса посилання" }), "example.com");
        await page.user.click(screen.getByRole("button", { name: "Застосувати" }));

        await waitFor(() => expect(changes.at(-1)).toContain('href="https://example.com"'));
        expect(changes.at(-1)).toContain("noopener noreferrer nofollow");
        expect(screen.queryByRole("textbox", { name: "Адреса посилання" })).not.toBeInTheDocument();
    });

    it("keeps a path and a mailto address as they are", async () => {
        const page = renderEditor();

        await typeAndSelect(page, "сторінка");
        await page.user.click(tool("Посилання"));
        await page.user.type(screen.getByRole("textbox", { name: "Адреса посилання" }), "/news/one{Enter}");
        await waitFor(() => expect(changes.at(-1)).toContain('href="/news/one"'));

        await page.user.keyboard("{Control>}a{/Control}");
        await page.user.click(tool("Посилання"));
        const address = screen.getByRole("textbox", { name: "Адреса посилання" });
        // The bar opens with the address of the link at the cursor.
        expect(address).toHaveValue("/news/one");
        await page.user.clear(address);
        await page.user.type(address, "mailto:a@b.ua");
        await page.user.click(screen.getByRole("button", { name: "Застосувати" }));

        await waitFor(() => expect(changes.at(-1)).toContain('href="mailto:a@b.ua"'));
    });

    it("removes the link when the address is emptied and with the unlink button", async () => {
        const page = renderEditor('<p><a href="https://old.example">стара</a> і <a href="https://two.example">друга</a></p>');

        await page.user.click(editor());
        await page.user.keyboard("{Control>}a{/Control}");
        await page.user.click(tool("Посилання"));
        const address = screen.getByRole("textbox", { name: "Адреса посилання" });
        await page.user.clear(address);
        await page.user.click(screen.getByRole("button", { name: "Застосувати" }));
        await waitFor(() => expect(changes.at(-1)).not.toContain("old.example"));

        // The unlink button works on a link that is still there.
        changes.length = 0;
        page.unmount();
        renderEditor('<p><a href="https://old.example">стара</a></p>');
        await page.user.click(editor());
        await page.user.keyboard("{Control>}a{/Control}");
        await page.user.click(tool("Прибрати посилання"));
        await waitFor(() => expect(changes.at(-1)).toContain("стара"));
        expect(changes.at(-1)).not.toContain("<a");
    });

    it("closes the link bar with Cancel and with Escape", async () => {
        const page = renderEditor();

        await page.user.click(tool("Посилання"));
        await page.user.click(screen.getByRole("button", { name: "Скасувати" }));
        expect(screen.queryByRole("textbox", { name: "Адреса посилання" })).not.toBeInTheDocument();

        await page.user.click(tool("Посилання"));
        await page.user.type(screen.getByRole("textbox", { name: "Адреса посилання" }), "{Escape}");
        expect(screen.queryByRole("textbox", { name: "Адреса посилання" })).not.toBeInTheDocument();
    });

    it("inserts a table and shows its tools only inside it", async () => {
        const page = renderEditor();
        expect(screen.queryByRole("button", { name: "Видалити таблицю" })).not.toBeInTheDocument();

        await page.user.click(editor());
        await page.user.click(tool("Таблиця"));

        const remove = await screen.findByRole("button", { name: "Видалити таблицю" });
        expect(editor().querySelectorAll("tr")).toHaveLength(3);
        expect(editor().querySelectorAll("th")).toHaveLength(3);

        const [addRow, addColumn, deleteRow, deleteColumn] = screen.getAllByRole("button", { name: /^(Рядок|Стовпець)$/ });
        await page.user.click(addRow as HTMLElement);
        await waitFor(() => expect(editor().querySelectorAll("tr")).toHaveLength(4));
        await page.user.click(addColumn as HTMLElement);
        await waitFor(() => expect(editor().querySelectorAll("tr:first-child > *")).toHaveLength(4));
        await page.user.click(deleteRow as HTMLElement);
        await waitFor(() => expect(editor().querySelectorAll("tr")).toHaveLength(3));
        await page.user.click(deleteColumn as HTMLElement);
        await waitFor(() => expect(editor().querySelectorAll("tr:first-child > *")).toHaveLength(3));

        await page.user.click(remove);
        await waitFor(() => expect(editor().querySelector("table")).toBeNull());
        expect(screen.queryByRole("button", { name: "Видалити таблицю" })).not.toBeInTheDocument();
    });

    it("enables undo and redo according to the history", async () => {
        const page = renderEditor();
        expect(tool("Скасувати (Ctrl+Z)")).toBeDisabled();
        expect(tool("Повторити (Ctrl+Shift+Z)")).toBeDisabled();

        await page.user.click(editor());
        await page.user.keyboard("abc");
        await waitFor(() => expect(tool("Скасувати (Ctrl+Z)")).toBeEnabled());

        await page.user.click(tool("Скасувати (Ctrl+Z)"));
        await waitFor(() => expect(tool("Повторити (Ctrl+Shift+Z)")).toBeEnabled());
        expect(editor()).not.toHaveTextContent("abc");

        await page.user.click(tool("Повторити (Ctrl+Shift+Z)"));
        await waitFor(() => expect(editor()).toHaveTextContent("abc"));
    });

    it("opens the hidden file input for a photo and for a gallery", async () => {
        const click = vi.spyOn(HTMLInputElement.prototype, "click").mockImplementation(() => undefined);
        const page = renderEditor();

        expect(fileInput()).toHaveAttribute("accept", expect.stringContaining("image/png"));
        expect(fileInput()).toHaveAttribute("multiple");
        await page.user.click(tool("Фото в тексті"));
        await page.user.click(tool("Галерея фото"));

        expect(click).toHaveBeenCalledTimes(2);
    });

    it("uploads a chosen photo and inserts it as an image", async () => {
        const calls = mockApi("post", "/api/v1/media", media("one"));
        renderEditor();

        fireEvent.change(fileInput(), { target: { files: [image("one.png")] } });

        await waitFor(() => expect(editor().querySelector("img")).not.toBeNull());
        const form = calls[0]?.body as FormData;
        expect((form.get("file") as File).name).toBe("one.png");
        expect(calls[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
        const picture = editor().querySelector("img") as HTMLImageElement;
        expect(picture.getAttribute("src")).toBe("/media/one");
        expect(picture.getAttribute("width")).toBe("800");
        await waitFor(() => expect(changes.at(-1)).toContain('src="/media/one"'));
        expect(uploads).toEqual([1, 0]);
    });

    it("uploads photos as a gallery of thumbnails that carry the full image", async () => {
        let counter = 0;
        mockApi("post", "/api/v1/media", () => json(media(`g${++counter}`)));
        renderEditor();

        const click = vi.spyOn(HTMLInputElement.prototype, "click").mockImplementation(() => undefined);
        fireEvent.click(tool("Галерея фото"));
        expect(click).toHaveBeenCalled();
        fireEvent.change(fileInput(), { target: { files: [image("a.png"), image("b.png")] } });

        await waitFor(() => expect(editor().querySelectorAll('div[data-type="gallery"] img')).toHaveLength(2));
        const tiles = Array.from(editor().querySelectorAll('div[data-type="gallery"] img'));
        expect(tiles.map((tile) => tile.getAttribute("src")).sort()).toEqual(["/media/g1/thumb", "/media/g2/thumb"]);
        expect(tiles.map((tile) => tile.getAttribute("data-full")).sort()).toEqual(["/media/g1", "/media/g2"]);
        expect(uploads.at(-1)).toBe(0);
    });

    it("grows the gallery around the cursor with the next gallery pick", async () => {
        mockApi("post", "/api/v1/media", media("more"));
        renderEditor('<div data-type="gallery"><img src="/media/a/thumb" data-full="/media/a"></div><p>після</p>');
        vi.spyOn(HTMLInputElement.prototype, "click").mockImplementation(() => undefined);

        expect(editor().querySelectorAll('div[data-type="gallery"] img')).toHaveLength(1);
        fireEvent.click(tool("Галерея фото"));
        fireEvent.change(fileInput(), { target: { files: [image("more.png")] } });

        await waitFor(() => expect(editor().querySelectorAll('div[data-type="gallery"] img')).toHaveLength(2));
        expect(editor().querySelectorAll('div[data-type="gallery"]')).toHaveLength(1);
    });

    it("uploads a pasted image and leaves a paste without files to the editor", async () => {
        const calls = mockApi("post", "/api/v1/media", media("pasted"));
        renderEditor();

        fireEvent.paste(editor(), { clipboardData: { files: [image("pasted.png")], getData: () => "", types: ["Files"] } });

        await waitFor(() => expect(editor().querySelector("img")).not.toBeNull());
        expect(calls).toHaveLength(1);
        expect(editor().querySelector("img")?.getAttribute("src")).toBe("/media/pasted");
    });

    it("shows the progress while photos upload", async () => {
        let release: () => void = () => undefined;
        const gate = new Promise<void>((resolve) => {
            release = resolve;
        });
        mockApi("post", "/api/v1/media", async () => {
            await gate;
            return json(media("slow"));
        });
        renderEditor();

        fireEvent.change(fileInput(), { target: { files: [image("a.png"), image("b.png")] } });

        expect(await screen.findByRole("status")).toHaveTextContent("Завантаження фото… (2)");
        expect(uploads).toEqual([2]);

        release();
        await waitFor(() => expect(editor().querySelectorAll("img").length).toBeGreaterThan(0));
        await waitFor(() => expect(screen.getByRole("status")).toBeEmptyDOMElement());
        expect(uploads).toEqual([2, 0]);
    });

    it("reports a failed upload with the server's message and inserts nothing", async () => {
        mockApi("post", "/api/v1/media", () => problem(400, "image_too_complex", "Фото занадто складне."));
        renderEditor();

        fireEvent.change(fileInput(), { target: { files: [image()] } });

        expect(await screen.findByText("Фото занадто складне.")).toBeInTheDocument();
        expect(editor().querySelector("img")).toBeNull();
        await waitFor(() => expect(uploads).toEqual([1, 0]));
        expect(within(screen.getByRole("status")).queryByText(/Завантаження/)).not.toBeInTheDocument();
    });

    it("ignores files that are not images", async () => {
        renderEditor();

        fireEvent.change(fileInput(), { target: { files: [new File(["x"], "note.txt", { type: "text/plain" })] } });
        fireEvent.paste(editor(), {
            clipboardData: { files: [new File(["x"], "note.txt", { type: "text/plain" })], getData: () => "", types: ["Files"] },
        });

        expect(uploads).toEqual([]);
        expect(editor().querySelector("img")).toBeNull();
    });
});
