import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { makeUserRef, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem, type RecordedRequest } from "@/test/server";
import { makeArticle, makeComment, makeDiscussion, makeReactions } from "@/features/news/testing/helpers";
import { ArticlePage } from "./ArticlePage";

/** The article id of the fixtures. */
const articleId = makeArticle().id;

/**
 * Renders an article with its discussion.
 * @param article The article.
 * @param discussion The discussion, or a responder.
 * @param state The history state (the discussion view).
 * @returns The rendered page and the discussion calls.
 */
function renderArticle(article = makeArticle(), discussion: Schemas["NewsDiscussionDto"] = makeDiscussion(), state?: unknown) {
    mockApi("get", "/api/v1/news/{slug}", article);
    const views = mockApi("post", "/api/v1/news/{id}/views", { viewCount: 43 });
    const calls = mockApi("get", "/api/v1/news/{articleId}/discussion", discussion);
    return { ...renderPage(<ArticlePage />, { path: "/news/:slug", url: `/news/${article.slug}`, state }), calls, views };
}

/**
 * The query of the last discussion request.
 * @param calls The recorded calls.
 * @returns The query values.
 */
function lastQuery(calls: RecordedRequest[]): Record<string, string> {
    return Object.fromEntries(calls.at(-1)?.query ?? []);
}

/**
 * The article element of a comment by its author name.
 * @param name The author's full name.
 * @returns Queries inside the comment.
 */
function comment(name: string) {
    return within(screen.getByRole("article", { name: `Коментар: ${name}` }));
}

/**
 * A thread of single replies, each under the one before: «Рівень 0» down to the given level.
 * @param deepest The level of the last reply.
 * @returns The comment that starts the thread.
 */
function nested(deepest: number) {
    let thread = makeComment({ depth: deepest, body: `Рівень ${deepest}` });
    for (let depth = deepest - 1; depth >= 0; depth--) {
        thread = makeComment({ depth, body: `Рівень ${depth}`, replies: [thread] });
    }

    return thread;
}

describe("ArticlePage", () => {
    it("shows the article with its author, views and body, the category only in the breadcrumbs", async () => {
        renderArticle();

        expect(await screen.findByRole("heading", { level: 1, name: "Відкриття нового корпусу" })).toBeInTheDocument();
        expect(screen.getByText("Урочисте відкриття відбудеться у п'ятницю.")).toBeInTheDocument();
        expect(screen.getByText("Текст новини")).toBeInTheDocument();
        await waitFor(() => expect(screen.getByTitle("Переглядів")).toHaveTextContent("43"));
        expect(screen.getByRole("link", { name: "Новини" })).toHaveAttribute("href", "/news");
        expect(screen.getAllByText("Оголошення")).toHaveLength(1);
        expect(screen.getByText("Автор новини")).toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "Редагувати" })).not.toBeInTheDocument();
    });

    it("counts the reader once and keeps the former number when the view was not recorded", async () => {
        const { views } = renderArticle();
        const refused = mockApi("post", "/api/v1/news/{id}/views", () => problem(503, "unavailable", "Недоступно."));

        await screen.findByRole("heading", { level: 1, name: "Відкриття нового корпусу" });
        await waitFor(() => expect(refused).toHaveLength(1));
        expect(refused[0]?.path).toBe(`/api/v1/news/${articleId}/views`);
        expect(views).toHaveLength(0);
        expect(screen.getByTitle("Переглядів")).toHaveTextContent("42");
        expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    });

    it("marks a draft and offers editing to its managers", async () => {
        const { views } = renderArticle(makeArticle({ publishedAt: null, canManage: true }));

        expect(await screen.findByText("Чернетка")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Редагувати" })).toHaveAttribute("href", `/news/manage/${articleId}`);
        expect(views).toHaveLength(0);
    });

    it("says when the article does not exist", async () => {
        mockApi("get", "/api/v1/news/{slug}", () => problem(404, "not_found", "Новину не знайдено або знято з публікації."));
        renderPage(<ArticlePage />, { path: "/news/:slug", url: "/news/missing" });

        expect(await screen.findByText("Можливо, її було видалено або знято з публікації.")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До новин" })).toHaveAttribute("href", "/news");
        expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    });

    it("keeps the frame and says in a toast when the article cannot be loaded", async () => {
        mockApi("get", "/api/v1/news/{slug}", () => Response.error());
        renderPage(<ArticlePage />, { path: "/news/:slug", url: "/news/any" });

        expect(await screen.findByRole("alert")).toHaveTextContent(
            "Не вдалося зв'язатися з сервером. Перевірте з'єднання й спробуйте ще раз.",
        );
        expect(screen.getByRole("heading", { level: 1, name: "Новина" })).toBeInTheDocument();
        expect(screen.queryByText("Новину не знайдено")).not.toBeInTheDocument();
    });
});

describe("Discussion", () => {
    it("invites the first comment and posts it with the CSRF header", async () => {
        const posted = mockApi("post", "/api/v1/news/{articleId}/comments", makeComment());
        const { user, calls } = renderArticle();

        expect(await screen.findByText("Коментарів ще немає. Напишіть перший.")).toBeInTheDocument();
        expect(lastQuery(calls)).toEqual({ page: "1", pageSize: "10", sort: "Oldest" });
        const box = screen.getByRole("textbox", { name: "Новий коментар" });
        await user.type(box, "  Чудова новина  ");
        await user.click(screen.getByRole("button", { name: "Надіслати" }));

        await waitFor(() => expect(posted[0]?.body).toEqual({ body: "Чудова новина", parentId: null }));
        expect(posted[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
        await waitFor(() => expect(box).toHaveValue(""));
    });

    it("does not send an empty comment", async () => {
        const { user } = renderArticle();

        await user.type(await screen.findByRole("textbox", { name: "Новий коментар" }), "   ");

        expect(screen.getByRole("button", { name: "Надіслати" })).toBeDisabled();
    });

    it("keeps a refused comment in the box and reports it", async () => {
        mockApi("post", "/api/v1/news/{articleId}/comments", () => problem(400, "validation", "Коментарі вимкнено."));
        const { user } = renderArticle();

        const box = await screen.findByRole("textbox", { name: "Новий коментар" });
        await user.type(box, "Текст");
        await user.click(screen.getByRole("button", { name: "Надіслати" }));

        expect(await screen.findByText("Коментарі вимкнено.")).toBeInTheDocument();
        expect(box).toHaveValue("Текст");
    });

    it("answers a comment and names whom a reply answers", async () => {
        const author = makeUserRef({ id: "u-2", fullName: "Бондар Олег" });
        const top = makeComment({
            author,
            replies: [makeComment({ depth: 1, author: makeUserRef({ id: "u-3", fullName: "Коваль Анна" }), replyTo: author })],
        });
        const posted = mockApi("post", "/api/v1/news/{articleId}/comments", makeComment());
        const { user } = renderArticle(makeArticle(), makeDiscussion({ comments: [top], commentCount: 2 }));

        await screen.findByRole("article", { name: "Коментар: Бондар Олег" });
        expect(comment("Коваль Анна").getByText("відповідь на коментар: Бондар Олег")).toBeInTheDocument();
        await user.click(comment("Бондар Олег").getAllByRole("button", { name: "Відповісти" })[0] as HTMLElement);
        await user.type(screen.getByRole("textbox", { name: "Відповідь на коментар" }), "Згоден");
        await user.click(
            within(screen.getByRole("textbox", { name: "Відповідь на коментар" }).closest("form") as HTMLElement).getByRole("button", {
                name: "Відповісти",
            }),
        );

        await waitFor(() => expect(posted[0]?.body).toEqual({ body: "Згоден", parentId: top.id }));
    });

    it("lets the author edit and delete their comment, others only react", async () => {
        const mine = makeComment({ author: makeUserRef({ id: "u-me", fullName: "Шевченко Тарас" }), canEdit: true, canDelete: true });
        const other = makeComment({ author: makeUserRef({ id: "u-2", fullName: "Бондар Олег" }) });
        const edited = mockApi("put", "/api/v1/news/{articleId}/comments/{commentId}", mine);
        const deleted = mockApi("delete", "/api/v1/news/{articleId}/comments/{commentId}");
        const { user } = renderArticle(makeArticle(), makeDiscussion({ comments: [mine, other] }));

        await screen.findByRole("article", { name: "Коментар: Бондар Олег" });
        expect(comment("Бондар Олег").queryByRole("button", { name: "Змінити" })).not.toBeInTheDocument();
        expect(comment("Бондар Олег").queryByRole("button", { name: "Видалити" })).not.toBeInTheDocument();

        await user.click(comment("Шевченко Тарас").getByRole("button", { name: "Змінити" }));
        const text = screen.getByRole("textbox", { name: "Текст коментаря" });
        expect(text).toHaveValue(mine.body);
        await user.clear(text);
        await user.type(text, "Виправлений текст");
        await user.click(screen.getByRole("button", { name: "Зберегти" }));
        await waitFor(() => expect(edited[0]?.body).toEqual({ body: "Виправлений текст" }));

        await user.click(comment("Шевченко Тарас").getByRole("button", { name: "Видалити" }));
        const dialog = (await screen.findByRole("heading", { name: "Видалити коментар?" })).closest("dialog") as HTMLElement;
        await user.click(within(dialog).getAllByRole("button", { name: "Видалити" }).at(-1) as HTMLElement);
        await waitFor(() => expect(deleted[0]?.path).toBe(`/api/v1/news/${articleId}/comments/${mine.id}`));
        expect(await screen.findByText("Коментар видалено")).toBeInTheDocument();
    });

    it("shows a deleted comment as a placeholder nobody can answer", async () => {
        const removed = makeComment({ isDeleted: true, body: "", replies: [makeComment({ depth: 1 })] });
        renderArticle(makeArticle(), makeDiscussion({ comments: [removed], commentCount: 2 }));

        const placeholder = await screen.findByRole("article", { name: "Коментар видалено." });
        expect(within(placeholder).getAllByRole("button", { name: "Відповісти" })).toHaveLength(1);
    });

    it("shows five replies and the rest on request", async () => {
        const replies = Array.from({ length: 7 }, (_, index) => makeComment({ depth: 1, body: `Відповідь ${index + 1}` }));
        const { user } = renderArticle(makeArticle(), makeDiscussion({ comments: [makeComment({ replies })], commentCount: 8 }));

        expect(await screen.findByText("Відповідь 5")).toBeInTheDocument();
        expect(screen.queryByText("Відповідь 6")).not.toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Ще відповідей: 2" }));

        expect(screen.getByText("Відповідь 7")).toBeInTheDocument();
    });

    it("sorts the threads and pages them", async () => {
        const comments = [makeComment(), makeComment()];
        const { user, calls } = renderArticle(makeArticle(), makeDiscussion({ comments, threadCount: 25, commentCount: 30 }));

        const order = await screen.findByRole("combobox", { name: "Порядок коментарів" });
        await user.click(order);
        const listbox = document.getElementById(order.getAttribute("aria-controls") ?? "") as HTMLElement;
        await user.click(within(listbox).getByRole("option", { name: "Нові" }));
        await waitFor(() => expect(lastQuery(calls).sort).toBe("Newest"));

        await user.click(screen.getByRole("link", { name: "Наступна сторінка" }));
        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ page: "2", sort: "Newest" }));
    });

    it("explains why a draft or an article with comments off takes no comments", async () => {
        const page = renderArticle(makeArticle(), makeDiscussion({ canComment: false, canReact: false }));
        expect(await screen.findByText("Реакції та коментарі з'являться після публікації.")).toBeInTheDocument();
        page.unmount();

        renderArticle(makeArticle(), makeDiscussion({ canComment: false, canReact: true }));
        expect(await screen.findByText("Коментарі до цієї новини вимкнено.")).toBeInTheDocument();
        expect(screen.queryByRole("textbox", { name: "Новий коментар" })).not.toBeInTheDocument();
    });

    it("shows what others wrote meanwhile when the reader refreshes the discussion", async () => {
        const { user } = renderArticle();
        await screen.findByText("Коментарів ще немає. Напишіть перший.");
        const later = makeComment({ body: "Написав інший читач" });
        mockApi("get", "/api/v1/news/{articleId}/discussion", makeDiscussion({ comments: [later] }));

        await user.click(screen.getByRole("button", { name: "Оновити" }));

        expect(await screen.findByText("Написав інший читач")).toBeInTheDocument();
    });

    it("shows the server's message when the comments cannot be loaded", async () => {
        mockApi("get", "/api/v1/news/{slug}", makeArticle());
        mockApi("get", "/api/v1/news/{articleId}/discussion", () => problem(500, "error", "Сервер недоступний."));
        renderPage(<ArticlePage />, { path: "/news/:slug", url: "/news/new-building" });

        expect(await screen.findByText("Сервер недоступний.")).toBeInTheDocument();
    });

    it("continues a branch deeper than six levels on its own and goes back to all comments", async () => {
        let deep = makeComment({ depth: 7, body: "Найглибша відповідь" });
        for (let depth = 6; depth >= 0; depth--) {
            deep = makeComment({ depth, body: `Рівень ${depth}`, replies: [deep] });
        }
        const scrolled = vi.spyOn(Element.prototype, "scrollIntoView").mockImplementation(() => undefined);
        const { user } = renderArticle(makeArticle(), makeDiscussion({ comments: [deep], commentCount: 8 }));

        expect(await screen.findByText("Рівень 6")).toBeInTheDocument();
        expect(screen.queryByText("Найглибша відповідь")).not.toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Продовжити гілку (1) →" }));

        expect(screen.getByText("Найглибша відповідь")).toBeInTheDocument();
        expect(screen.queryByText("Рівень 0")).not.toBeInTheDocument();
        expect(scrolled).toHaveBeenCalled();
        await user.click(screen.getByRole("button", { name: "До всіх коментарів" }));
        expect(screen.getByText("Рівень 0")).toBeInTheDocument();
        scrolled.mockRestore();
    });

    it("draws only two levels of replies in place on a phone", async () => {
        const phone = vi
            .spyOn(window, "matchMedia")
            .mockImplementation((query: string) => ({ matches: query === "(max-width: 767.98px)", media: query }) as MediaQueryList);
        const scrolled = vi.spyOn(Element.prototype, "scrollIntoView").mockImplementation(() => undefined);
        const { user } = renderArticle(makeArticle(), makeDiscussion({ comments: [nested(4)], commentCount: 5 }));

        expect(await screen.findByText("Рівень 2")).toBeInTheDocument();
        expect(screen.queryByText("Рівень 3")).not.toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: /^Продовжити гілку/ }));

        expect(screen.getByText("Рівень 4")).toBeInTheDocument();
        expect(screen.queryByText("Рівень 1")).not.toBeInTheDocument();
        scrolled.mockRestore();
        phone.mockRestore();
    });

    it("folds a branch to one line and opens it again", async () => {
        const removed = makeComment({ isDeleted: true, body: "", replies: [makeComment({ depth: 1, body: "Відповідь лишилась" })] });
        const { user } = renderArticle(makeArticle(), makeDiscussion({ comments: [removed], commentCount: 2 }));
        await screen.findByText("Відповідь лишилась");

        await user.click(screen.getAllByRole("button", { name: "Згорнути гілку" })[0] as HTMLElement);
        expect(screen.queryByText("Відповідь лишилась")).not.toBeInTheDocument();
        const folded = screen.getByRole("button", { expanded: false, name: /Коментар видалено\..*відповідей: 1/ });
        await user.click(folded);
        expect(screen.getByText("Відповідь лишилась")).toBeInTheDocument();
    });

    it("reacts to a comment and reports an action the server refuses", async () => {
        const target = makeComment({ author: makeUserRef({ id: "u-2", fullName: "Бондар Олег" }) });
        let attempt = 0;
        const reacted = mockApi("post", "/api/v1/news/{articleId}/comments/{commentId}/reactions/{kind}", () =>
            ++attempt === 1 ? problem(403, "forbidden", "Реакції вимкнено.") : Response.json(makeReactions()),
        );
        const { user } = renderArticle(makeArticle(), makeDiscussion({ comments: [target] }));
        await screen.findByRole("article", { name: "Коментар: Бондар Олег" });

        await user.click(comment("Бондар Олег").getByRole("button", { name: "Поставити реакцію" }));
        await user.click(comment("Бондар Олег").getByRole("menuitemradio", { name: "Подобається" }));
        expect(await screen.findByText("Реакції вимкнено.")).toBeInTheDocument();

        await user.click(comment("Бондар Олег").getByRole("button", { name: "Поставити реакцію" }));
        await user.click(comment("Бондар Олег").getByRole("menuitemradio", { name: "Оплески" }));
        await waitFor(() => expect(reacted).toHaveLength(2));
        expect(reacted[1]?.path).toBe(`/api/v1/news/${articleId}/comments/${target.id}/reactions/Clap`);
    });

    it("sends a reply with Ctrl+Enter and closes the forms with Escape or their cancel button", async () => {
        const mine = makeComment({ author: makeUserRef({ id: "u-me", fullName: "Шевченко Тарас" }), canEdit: true });
        const posted = mockApi("post", "/api/v1/news/{articleId}/comments", makeComment());
        const { user } = renderArticle(makeArticle(), makeDiscussion({ comments: [mine] }));
        await screen.findByRole("article", { name: "Коментар: Шевченко Тарас" });

        await user.click(comment("Шевченко Тарас").getByRole("button", { name: "Відповісти" }));
        const reply = screen.getByRole("textbox", { name: "Відповідь на коментар" });
        await user.type(reply, "{Escape}");
        expect(screen.queryByRole("textbox", { name: "Відповідь на коментар" })).not.toBeInTheDocument();

        await user.click(comment("Шевченко Тарас").getByRole("button", { name: "Відповісти" }));
        // A blank reply is not sent.
        await user.type(screen.getByRole("textbox", { name: "Відповідь на коментар" }), "   {Control>}{Enter}{/Control}");
        expect(posted).toHaveLength(0);
        await user.type(screen.getByRole("textbox", { name: "Відповідь на коментар" }), "Дякую{Control>}{Enter}{/Control}");
        await waitFor(() => expect(posted[0]?.body).toEqual({ body: "Дякую", parentId: mine.id }));
        await waitFor(() => expect(screen.queryByRole("textbox", { name: "Відповідь на коментар" })).not.toBeInTheDocument());

        await user.click(comment("Шевченко Тарас").getByRole("button", { name: "Змінити" }));
        await user.click(screen.getByRole("button", { name: "Скасувати" }));
        expect(screen.queryByRole("textbox", { name: "Текст коментаря" })).not.toBeInTheDocument();
    });

    it("takes the reader to the last page after a new thread and shows its end", async () => {
        const scrolled = vi.spyOn(Element.prototype, "scrollIntoView").mockImplementation(() => undefined);
        const comments = Array.from({ length: 10 }, () => makeComment());
        mockApi("post", "/api/v1/news/{articleId}/comments", makeComment());
        const { user, calls } = renderArticle(makeArticle(), makeDiscussion({ comments, threadCount: 10, commentCount: 10, pageSize: 10 }));
        await screen.findAllByRole("article", { name: /^Коментар:/ });

        await user.type(screen.getByRole("textbox", { name: "Новий коментар" }), "Нова тема");
        await user.click(screen.getByRole("button", { name: "Надіслати" }));

        await waitFor(() => expect(lastQuery(calls)).toMatchObject({ page: "2", sort: "Oldest" }));
        await waitFor(() => expect(scrolled).toHaveBeenCalled());
        scrolled.mockRestore();
    });

    it("scrolls to the comment a link names", async () => {
        const target = makeComment({ body: "Ось тут" });
        const scrolled = vi.spyOn(Element.prototype, "scrollIntoView").mockImplementation(() => undefined);
        mockApi("get", "/api/v1/news/{slug}", makeArticle());
        mockApi("get", "/api/v1/news/{articleId}/discussion", makeDiscussion({ comments: [target] }));
        renderPage(<ArticlePage />, { path: "/news/:slug", url: `/news/${makeArticle().slug}#comment-${target.id}` });

        await screen.findByText("Ось тут");
        await waitFor(() => expect(scrolled.mock.contexts).toContainEqual(document.getElementById(`comment-${target.id}`)));
        scrolled.mockRestore();
    });

    it("opens the branch of a linked comment too deep for the list, and all the comments on request", async () => {
        const scrolled = vi.spyOn(Element.prototype, "scrollIntoView").mockImplementation(() => undefined);
        const top = nested(8);
        const path = [top];
        while (path.at(-1)?.replies[0]) {
            path.push(path.at(-1)?.replies[0] as (typeof path)[number]);
        }
        const target = path.at(-1) as (typeof path)[number];
        mockApi("get", "/api/v1/news/{slug}", makeArticle());
        mockApi("post", "/api/v1/news/{id}/views", { viewCount: 43 });
        mockApi("get", "/api/v1/news/{articleId}/discussion", makeDiscussion({ comments: [top], commentCount: 9 }));
        const { user } = renderPage(<ArticlePage />, {
            path: "/news/:slug",
            url: `/news/${makeArticle().slug}#comment-${target.id}`,
        });

        // The comment shows under the one it answers.
        expect(await screen.findByText("Рівень 8")).toBeInTheDocument();
        expect(screen.getByText("Рівень 7")).toBeInTheDocument();
        expect(screen.queryByText("Рівень 6")).not.toBeInTheDocument();
        await waitFor(() => expect(scrolled.mock.contexts).toContainEqual(document.getElementById(`comment-${target.id}`)));

        await user.click(screen.getByRole("button", { name: "До всіх коментарів" }));
        expect(screen.getByText("Рівень 0")).toBeInTheDocument();
        expect(screen.queryByText("Рівень 8")).not.toBeInTheDocument();
        scrolled.mockRestore();
    });

    it("opens a linked reply beyond the first five on its own", async () => {
        const scrolled = vi.spyOn(Element.prototype, "scrollIntoView").mockImplementation(() => undefined);
        const replies = Array.from({ length: 7 }, (_, index) => makeComment({ depth: 1, body: `Відповідь ${index + 1}` }));
        mockApi("get", "/api/v1/news/{slug}", makeArticle());
        mockApi("post", "/api/v1/news/{id}/views", { viewCount: 43 });
        mockApi("get", "/api/v1/news/{articleId}/discussion", makeDiscussion({ comments: [makeComment({ replies })], commentCount: 8 }));
        renderPage(<ArticlePage />, { path: "/news/:slug", url: `/news/${makeArticle().slug}#comment-${replies[6]?.id}` });

        expect(await screen.findByText("Відповідь 7")).toBeInTheDocument();
        expect(screen.queryByText("Відповідь 1")).not.toBeInTheDocument();
        expect(screen.getByRole("button", { name: "До всіх коментарів" })).toBeInTheDocument();
        scrolled.mockRestore();
    });

    it("loads the rest of a long thread in parts and keeps it after a refresh", async () => {
        const first = makeComment({ depth: 1, body: "Перша відповідь" });
        const thread = makeComment({ body: "Довга гілка", replies: [first], replyCount: 3, moreAfter: "place-1" });
        const parts = mockApi("get", "/api/v1/news/{articleId}/comments/{commentId}/replies", ({ query }) =>
            Response.json(
                query.get("after") === "place-1"
                    ? { replies: [makeComment({ parentId: thread.id, depth: 1, body: "Друга відповідь" })], moreAfter: "place-2" }
                    : { replies: [makeComment({ parentId: first.id, depth: 2, body: "Третя відповідь" })], moreAfter: null },
            ),
        );
        const { user } = renderArticle(makeArticle(), makeDiscussion({ comments: [thread], commentCount: 4 }));

        await user.click(await screen.findByRole("button", { name: "Завантажити ще відповіді цього обговорення: 2" }));
        expect(await screen.findByText("Друга відповідь")).toBeInTheDocument();
        await user.click(await screen.findByRole("button", { name: "Завантажити ще відповіді цього обговорення: 1" }));
        expect(await screen.findByText("Третя відповідь")).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: /^Завантажити ще відповіді/ })).not.toBeInTheDocument();

        const before = parts.length;
        await user.click(screen.getByRole("button", { name: "Оновити" }));
        await waitFor(() => expect(parts.length).toBe(before + 2));
        expect(screen.getByText("Третя відповідь")).toBeInTheDocument();
    });
});
