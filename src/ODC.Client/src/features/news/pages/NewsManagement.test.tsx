import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { makePage } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { json, mockApi, problem, type RecordedRequest } from "@/test/server";
import { makeArticle, makeNewsItem, newsCategories, newsCategory } from "@/features/news/testing/helpers";
import { NewsEditorPage } from "./NewsEditorPage";
import { NewsManagePage } from "./NewsManagePage";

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

/**
 * The query of the last list request.
 * @param calls The recorded calls.
 * @returns The query values.
 */
function lastQuery(calls: RecordedRequest[]): Record<string, string> {
    return Object.fromEntries(calls.at(-1)?.query ?? []);
}

// The categories come from the server, as its table lists them.
beforeEach(() => {
    mockApi("get", "/api/v1/news-categories", newsCategories);
});

describe("NewsManagePage", () => {
    it("lists drafts and published articles with their state, category and edit links", async () => {
        const calls = mockApi(
            "get",
            "/api/v1/news",
            makePage([
                makeNewsItem({ id: "n-1", title: "Опублікована", isPinned: true }),
                makeNewsItem({
                    id: "n-2",
                    title: "Чернетка новини",
                    category: newsCategory("maintenance"),
                    publishedAt: null,
                }),
            ]),
        );
        renderPage(<NewsManagePage />, { path: "/news/manage" });

        const published = (await screen.findByRole("link", { name: /^Опублікована/ })).closest("tr") as HTMLElement;
        expect(within(published).getByText("Опубліковано")).toBeInTheDocument();
        expect(within(published).getByText("Закріплено")).toBeInTheDocument();
        expect(within(published).getByText("Нові можливості")).toBeInTheDocument();
        const draft = screen.getByRole("link", { name: /^Чернетка новини/ }).closest("tr") as HTMLElement;
        expect(within(draft).getByText("Чернетка")).toBeInTheDocument();
        expect(within(draft).getByText("Технічні роботи")).toBeInTheDocument();
        // The title is the one link of the row.
        expect(within(draft).getAllByRole("link")).toEqual([screen.getByRole("link", { name: /^Чернетка новини/ })]);
        expect(screen.getByRole("link", { name: /^Чернетка новини/ })).toHaveAttribute("href", "/news/manage/n-2");
        expect(lastQuery(calls)).toMatchObject({ IncludeDrafts: "true", Page: "1" });
        expect(screen.getByRole("link", { name: "Створити новину" })).toHaveAttribute("href", "/news/manage/new");
    });

    it("opens an article by a press anywhere in its row", async () => {
        mockApi("get", "/api/v1/news", makePage([makeNewsItem({ id: "n-1", title: "Опублікована" })]));
        const { user } = renderPage(<NewsManagePage />, { path: "/news/manage" });

        const row = (await screen.findByRole("link", { name: "Опублікована" })).closest("tr") as HTMLElement;
        await user.click(within(row).getByText("Опубліковано"));

        expect(await navigatedTo()).toBe("/news/manage/n-1");
    });

    it("searches the articles from the first page", async () => {
        const calls = mockApi("get", "/api/v1/news", makePage([makeNewsItem()]));
        const page = renderPage(<NewsManagePage />, { path: "/news/manage", state: { view: "page=3" } });
        await screen.findByRole("searchbox");

        await page.user.type(screen.getByRole("searchbox"), "корпус{Enter}");

        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ Search: "корпус", Page: "1" }));
    });

    it("asks for ten articles a page and sorts by every column on the server", async () => {
        const calls = mockApi("get", "/api/v1/news", makePage([makeNewsItem()], { pageSize: 10, totalCount: 11 }));
        const page = renderPage(<NewsManagePage />, { path: "/news/manage" });
        await screen.findByRole("table");
        expect(lastQuery(calls)).toMatchObject({ Page: "1", PageSize: "10" });

        for (const [heading, sortBy] of [
            ["Заголовок", "title"],
            ["Статус", "status"],
            ["Опубліковано", "published"],
            ["Змінено", "updated"],
            ["Автор", "author"],
        ] as const) {
            await page.user.click(screen.getByRole("button", { name: heading }));
            await waitFor(() => expect(lastQuery(calls)).toMatchObject({ SortBy: sortBy, Descending: "false" }));
        }

        await page.user.click(screen.getByRole("button", { name: "Автор" }));
        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ SortBy: "author", Descending: "true" }));

        await page.user.click(screen.getByRole("link", { name: "Наступна сторінка" }));
        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ SortBy: "author", Page: "2" }));
    });

    it("says when there is nothing yet and offers to write the first article", async () => {
        mockApi("get", "/api/v1/news", makePage([]));
        renderPage(<NewsManagePage />, { path: "/news/manage" });

        expect(await screen.findByText("Новин ще немає")).toBeInTheDocument();
        expect(screen.getAllByRole("link", { name: "Створити новину" })).toHaveLength(2);
        expect(screen.queryByRole("button", { name: "Скинути фільтри" })).not.toBeInTheDocument();
    });

    it("does not call an empty search an empty list, and leads out of it", async () => {
        const calls = mockApi("get", "/api/v1/news", ({ query }) => json(makePage(query.get("Search") ? [] : [makeNewsItem()])));
        const page = renderPage(<NewsManagePage />, { path: "/news/manage", state: { view: "search=немає&sortBy=title" } });

        expect(await screen.findByText("Новин не знайдено")).toBeInTheDocument();
        expect(screen.queryByText("Новин ще немає")).not.toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Скинути фільтри" }));

        expect(await screen.findByRole("link", { name: /^Відкриття нового корпусу/ })).toBeInTheDocument();
        expect(lastQuery(calls)).toMatchObject({ SortBy: "title" });
        expect(lastQuery(calls).Search).toBeUndefined();
    });

    it("shows the server's message when the list fails", async () => {
        mockApi("get", "/api/v1/news", () => problem(500, "error", "Сервер недоступний."));
        renderPage(<NewsManagePage />, { path: "/news/manage" });

        expect(await screen.findByText("Сервер недоступний.")).toBeInTheDocument();
    });
});

describe("NewsEditorPage", () => {
    /**
     * Renders the editor of a new article.
     * @returns The rendered page.
     */
    function renderNew() {
        return renderPage(<NewsEditorPage />, { path: "/news/manage/new" });
    }

    /**
     * Renders the editor of an existing article.
     * @param article The article.
     * @returns The rendered page.
     */
    function renderExisting(article = makeArticle({ canManage: true })) {
        mockApi("get", "/api/v1/news/{id}", article);
        return renderPage(<NewsEditorPage />, { path: "/news/manage/:id", url: `/news/manage/${article.id}` });
    }

    it("offers a new article one button to publish, which says who will read it, and one to keep a draft", async () => {
        renderNew();

        expect(await screen.findByRole("heading", { name: "Створити новину" })).toBeInTheDocument();
        expect(screen.getByRole("combobox", { name: "Категорія" })).toHaveTextContent("Нові можливості");
        expect(screen.queryByRole("combobox", { name: "Організація" })).not.toBeInTheDocument();
        const publish = screen.getByRole("button", { name: "Опублікувати" });
        expect(publish).toHaveAttribute("type", "submit");
        expect(publish).toHaveAccessibleDescription("Після публікації новину побачать усі користувачі кабінету в кожній організації.");
        expect(screen.getByRole("button", { name: "Зберегти чернетку" })).toBeInTheDocument();
        expect(screen.getByRole("checkbox", { name: /Дозволити коментарі/ })).toBeChecked();
        expect(screen.getByRole("checkbox", { name: /Закріпити зверху/ })).not.toBeChecked();
        expect(screen.queryByRole("button", { name: "Видалити" })).not.toBeInTheDocument();
    });

    it("asks for a title, a summary and a text", async () => {
        const created = mockApi("post", "/api/v1/news", { id: "never" });
        const page = renderNew();

        await page.user.click(await screen.findByRole("button", { name: "Опублікувати" }));

        expect(await screen.findByText("Вкажіть заголовок.")).toBeInTheDocument();
        expect(screen.getByText("Вкажіть анонс.")).toBeInTheDocument();
        expect(screen.getByText("Напишіть текст новини.")).toBeInTheDocument();
        expect(created).toHaveLength(0);
    });

    it("keeps a draft with every setting and returns to the list without a question", async () => {
        const created = mockApi("post", "/api/v1/news", { id: "n-9" });
        const page = renderNew();

        await page.user.type(await screen.findByRole("textbox", { name: /Заголовок/ }), "  Новий корпус  ");
        await page.user.type(screen.getByRole("textbox", { name: /Анонс/ }), "Відкриття у п'ятницю");
        await page.user.click(screen.getByRole("textbox", { name: "Текст новини" }));
        await page.user.keyboard("Запрошуємо всіх");
        await page.user.click(screen.getByRole("checkbox", { name: /Закріпити зверху/ }));
        await page.user.click(screen.getByRole("button", { name: "Зберегти чернетку" }));

        expect(await screen.findByText("Чернетку збережено")).toBeInTheDocument();
        expect(await navigatedTo()).toBe("/news/manage");
        expect(screen.queryByRole("heading", { name: "Вийти без збереження?" })).not.toBeInTheDocument();
        expect(created[0]?.body).toMatchObject({
            title: "Новий корпус",
            summary: "Відкриття у п'ятницю",
            category: "feature",
            isPinned: true,
            publish: false,
            removeCover: false,
            allowComments: true,
        });
        expect((created[0]?.body as { body: string }).body).toContain("Запрошуємо всіх");
        expect(created[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
    });

    it("edits an existing article with its current values", async () => {
        const updated = mockApi("put", "/api/v1/news/{id}");
        const article = makeArticle({
            canManage: true,
            isPinned: true,
            allowComments: false,
        });
        const page = renderExisting(article);

        const title = await screen.findByRole("textbox", { name: /Заголовок/ });
        expect(screen.getByRole("heading", { name: "Редагування новини" })).toBeInTheDocument();
        expect(title).toHaveValue(article.title);
        expect(screen.getByText("Новину бачать усі користувачі кабінету в кожній організації.")).toBeInTheDocument();
        expect(screen.getByRole("checkbox", { name: /Дозволити коментарі/ })).not.toBeChecked();
        await page.user.clear(title);
        await page.user.type(title, "Оновлений заголовок");
        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));

        expect(await screen.findByText("Новину збережено")).toBeInTheDocument();
        expect(await navigatedTo()).toBe("/news/manage");
        expect(updated[0]?.path).toBe(`/api/v1/news/${article.id}`);
        expect(updated[0]?.body).toMatchObject({
            title: "Оновлений заголовок",
            isPinned: true,
            allowComments: false,
            publish: true,
        });
    });

    it("takes a published article down", async () => {
        const updated = mockApi("put", "/api/v1/news/{id}");
        const page = renderExisting();

        await page.user.click(await screen.findByRole("button", { name: "Зняти з публікації" }));

        expect(await screen.findByText("Новину знято з публікації")).toBeInTheDocument();
        expect(await navigatedTo()).toBe("/news/manage");
        expect(updated[0]?.body).toMatchObject({ publish: false });
    });

    it("publishes a draft", async () => {
        const updated = mockApi("put", "/api/v1/news/{id}");
        const page = renderExisting(makeArticle({ canManage: true, publishedAt: null }));

        expect(await screen.findByRole("button", { name: "Зберегти чернетку" })).toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Опублікувати" }));

        expect(await screen.findByText("Новину опубліковано")).toBeInTheDocument();
        expect(await navigatedTo()).toBe("/news/manage");
        expect(updated[0]?.body).toMatchObject({ publish: true });
    });

    it("lets an untouched form go", async () => {
        const page = renderExisting();
        await screen.findByRole("heading", { name: "Редагування новини" });
        await page.user.click(screen.getByRole("link", { name: "Керування" }));
        expect(await navigatedTo()).toBe("/news/manage");
    });

    it("asks before the text is lost", async () => {
        const page = renderExisting();
        const editor = await screen.findByRole("textbox", { name: "Текст новини" });
        await page.user.click(editor);
        await page.user.keyboard("Ще одне речення");
        await waitFor(() => expect(editor).toHaveTextContent("Ще одне речення"));
        await page.user.click(screen.getByRole("link", { name: "Керування" }));
        const dialog = (await screen.findByRole("heading", { name: "Вийти без збереження?" })).closest("dialog") as HTMLElement;
        await page.user.click(within(dialog).getByRole("button", { name: "Скасувати" }));
        expect(screen.getByRole("heading", { name: "Редагування новини" })).toBeInTheDocument();

        await page.user.click(screen.getByRole("link", { name: "Керування" }));
        const again = (await screen.findByRole("heading", { name: "Вийти без збереження?" })).closest("dialog") as HTMLElement;
        await page.user.click(within(again).getByRole("button", { name: "Вийти без збереження" }));
        expect(await navigatedTo()).toBe("/news/manage");
    });

    it("deletes an article after confirmation", async () => {
        const removed = mockApi("delete", "/api/v1/news/{id}");
        const page = renderExisting();

        await page.user.click(await screen.findByRole("button", { name: "Видалити" }));
        const dialog = (await screen.findByRole("heading", { name: "Видалити новину?" })).closest("dialog") as HTMLElement;
        await page.user.click(within(dialog).getAllByRole("button", { name: "Видалити" }).at(-1) as HTMLElement);

        expect(await screen.findByText("Новину видалено")).toBeInTheDocument();
        expect(await navigatedTo()).toBe("/news/manage");
        expect(removed).toHaveLength(1);
    });

    it("reports a refused save and stays on the form", async () => {
        mockApi("put", "/api/v1/news/{id}", () => problem(403, "forbidden", "Керувати новинами Вам не дозволено."));
        const page = renderExisting();

        await page.user.click(await screen.findByRole("button", { name: "Зберегти зміни" }));

        expect(await screen.findByText("Керувати новинами Вам не дозволено.")).toBeInTheDocument();
        expect(screen.getByRole("heading", { name: "Редагування новини" })).toBeInTheDocument();
    });

    /**
     * The file input of the cover (the editor's own input for photos in the text comes first).
     * @returns The input.
     */
    function coverInput(): HTMLInputElement {
        return Array.from(document.querySelectorAll<HTMLInputElement>('input[type="file"]')).at(-1) as HTMLInputElement;
    }

    /**
     * A picture file.
     * @param name The file name.
     * @param size A size to pretend, in bytes.
     * @returns The file.
     */
    function picture(name: string, size?: number): File {
        const file = new File(["png"], name, { type: "image/png" });
        if (size !== undefined) {
            Object.defineProperty(file, "size", { value: size });
        }

        return file;
    }

    it("uploads the cover of a new article after it is created", async () => {
        const created = mockApi("post", "/api/v1/news", { id: "n-9" });
        const cover = mockApi("put", "/api/v1/news/{id}/cover");
        const page = renderNew();

        await page.user.type(await screen.findByRole("textbox", { name: /Заголовок/ }), "Новий корпус");
        await page.user.type(screen.getByRole("textbox", { name: /Анонс/ }), "Відкриття");
        await page.user.click(screen.getByRole("textbox", { name: "Текст новини" }));
        await page.user.keyboard("Запрошуємо");
        fireEvent.change(coverInput(), { target: { files: [picture("cover.png")] } });
        expect(await screen.findByText("cover.png")).toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Опублікувати" }));

        expect(await screen.findByText("Новину опубліковано")).toBeInTheDocument();
        expect(await navigatedTo()).toBe("/news/manage");
        expect(created).toHaveLength(1);
        expect(created[0]?.body).toMatchObject({ publish: true });
        expect(cover).toHaveLength(1);
        expect(cover[0]?.path).toBe("/api/v1/news/n-9/cover");
        expect((cover[0]?.body as FormData).get("file")).toBeInstanceOf(File);
        expect(((cover[0]?.body as FormData).get("file") as File).name).toBe("cover.png");
        expect(cover[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
    });

    it("changes the article it has already created when the cover was refused", async () => {
        const created = mockApi("post", "/api/v1/news", { id: "n-9" });
        const updated = mockApi("put", "/api/v1/news/{id}");
        let refused = true;
        const cover = mockApi("put", "/api/v1/news/{id}/cover", () =>
            refused ? problem(400, "image_too_complex", "Зображення не вдалося обробити.") : new Response(null, { status: 204 }),
        );
        const page = renderNew();

        await page.user.type(await screen.findByRole("textbox", { name: /Заголовок/ }), "Новий корпус");
        await page.user.type(screen.getByRole("textbox", { name: /Анонс/ }), "Відкриття");
        await page.user.click(screen.getByRole("textbox", { name: "Текст новини" }));
        await page.user.keyboard("Запрошуємо");
        fireEvent.change(coverInput(), { target: { files: [picture("bad.png")] } });
        await page.user.click(screen.getByRole("button", { name: "Опублікувати" }));

        expect(await screen.findByText("Новину збережено без обкладинки. Зображення не вдалося обробити.")).toBeInTheDocument();
        expect(screen.queryByText("Новину опубліковано")).not.toBeInTheDocument();
        // The article is public now, and the form says so.
        expect(await screen.findByRole("button", { name: "Зняти з публікації" })).toBeInTheDocument();

        refused = false;
        fireEvent.change(coverInput(), { target: { files: [picture("good.png")] } });
        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));

        expect(await screen.findByText("Новину збережено")).toBeInTheDocument();
        expect(await navigatedTo()).toBe("/news/manage");
        expect(created).toHaveLength(1);
        expect(updated.map(({ path }) => path)).toEqual(["/api/v1/news/n-9"]);
        expect(((cover.at(-1)?.body as FormData).get("file") as File).name).toBe("good.png");
    });

    it("shows a chosen cover and takes it back", async () => {
        const updated = mockApi("put", "/api/v1/news/{id}");
        const cover = mockApi("put", "/api/v1/news/{id}/cover");
        const page = renderExisting(makeArticle({ canManage: true, coverImageUrl: "/media/cover-1" }));

        await screen.findByRole("heading", { name: "Редагування новини" });
        fireEvent.change(coverInput(), { target: { files: [picture("new.png")] } });
        expect(await screen.findByText("new.png")).toBeInTheDocument();
        expect(document.querySelector('img[src^="blob:"]')).not.toBeNull();
        expect(document.querySelector('img[src="/media/cover-1"]')).toBeNull();

        await page.user.click(screen.getByRole("button", { name: "Прибрати" }));
        expect(document.querySelector('img[src^="blob:"]')).toBeNull();
        expect(document.querySelector('img[src="/media/cover-1"]')).not.toBeNull();

        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));
        expect(await navigatedTo()).toBe("/news/manage");
        expect(updated).toHaveLength(1);
        expect(cover).toHaveLength(0);
    });

    it("uploads the cover of an existing article after it is saved", async () => {
        const updated = mockApi("put", "/api/v1/news/{id}");
        const cover = mockApi("put", "/api/v1/news/{id}/cover");
        const article = makeArticle({ canManage: true });
        const page = renderExisting(article);

        await screen.findByRole("heading", { name: "Редагування новини" });
        fireEvent.change(coverInput(), { target: { files: [picture("new.png")] } });
        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));

        expect(await navigatedTo()).toBe("/news/manage");
        expect(updated).toHaveLength(1);
        expect(cover[0]?.path).toBe(`/api/v1/news/${article.id}/cover`);
        expect(((cover[0]?.body as FormData).get("file") as File).name).toBe("new.png");
    });

    it("refuses a cover larger than 15 MB", async () => {
        const updated = mockApi("put", "/api/v1/news/{id}");
        const cover = mockApi("put", "/api/v1/news/{id}/cover");
        const page = renderExisting();

        await screen.findByRole("heading", { name: "Редагування новини" });
        fireEvent.change(coverInput(), { target: { files: [picture("huge.png", 16 * 1024 * 1024)] } });

        expect(await screen.findByText("Зображення не може бути більшим за 15 МБ.")).toBeInTheDocument();
        expect(screen.queryByText("huge.png")).not.toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));
        expect(await navigatedTo()).toBe("/news/manage");
        expect(updated).toHaveLength(1);
        expect(cover).toHaveLength(0);
    });

    it("asks to wait while a photo of the text is still uploading", async () => {
        let release: () => void = () => undefined;
        const gate = new Promise<void>((resolve) => {
            release = resolve;
        });
        mockApi("post", "/api/v1/media", async () => {
            await gate;
            return json({ id: "m-1", url: "/media/m-1", thumbnailUrl: "/media/m-1/thumb", width: 10, height: 10, size: 1 });
        });
        const updated = mockApi("put", "/api/v1/news/{id}");
        const page = renderExisting();

        await screen.findByRole("heading", { name: "Редагування новини" });
        fireEvent.change(document.querySelector('input[type="file"]') as HTMLInputElement, { target: { files: [picture("text.png")] } });
        expect(await screen.findByText(/Завантаження фото… \(1\)/)).toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));

        expect(await screen.findByText("Дочекайтеся, поки завантажаться фото.")).toBeInTheDocument();
        expect(updated).toHaveLength(0);
        release();
        await waitFor(() => expect(screen.queryByText(/Завантаження фото…/)).not.toBeInTheDocument());
    });

    it("shows the current cover and removes it on request, which can be taken back before the save", async () => {
        const updated = mockApi("put", "/api/v1/news/{id}");
        const page = renderExisting(makeArticle({ canManage: true, coverImageUrl: "/media/cover-1" }));

        await screen.findByRole("heading", { name: "Редагування новини" });
        expect(document.querySelector('img[src="/media/cover-1"]')).not.toBeNull();
        const removal = screen.getByRole("checkbox", { name: "Прибрати обкладинку" });
        await page.user.click(removal);
        expect(document.querySelector('img[src="/media/cover-1"]')).toBeNull();
        await page.user.click(removal);
        expect(document.querySelector('img[src="/media/cover-1"]')).not.toBeNull();
        await page.user.click(removal);
        await page.user.click(screen.getByRole("button", { name: "Зберегти зміни" }));

        expect(await navigatedTo()).toBe("/news/manage");
        expect(updated[0]?.body).toMatchObject({ removeCover: true });
    });

    it("reports a refused deletion and stays on the page", async () => {
        mockApi("delete", "/api/v1/news/{id}", () => problem(403, "forbidden", "Видаляти цю новину заборонено."));
        const page = renderExisting();

        await page.user.click(await screen.findByRole("button", { name: "Видалити" }));
        const dialog = (await screen.findByRole("heading", { name: "Видалити новину?" })).closest("dialog") as HTMLElement;
        await page.user.click(within(dialog).getAllByRole("button", { name: "Видалити" }).at(-1) as HTMLElement);

        expect(await screen.findByText("Видаляти цю новину заборонено.")).toBeInTheDocument();
        expect(screen.getByRole("heading", { name: "Редагування новини" })).toBeInTheDocument();
    });
});
