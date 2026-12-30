import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makePage, makeUserRef, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { json, mockApi, problem } from "@/test/server";
import { DocumentComments } from "./DocumentComments";

/**
 * A comment.
 * @param overrides Changed fields.
 * @returns The comment.
 */
function makeComment(overrides: Partial<Schemas["DocumentCommentDto"]> = {}): Schemas["DocumentCommentDto"] {
    return {
        id: "c-1",
        author: makeUserRef(),
        position: "Начальник відділу",
        body: "Перевірте додаток 2.",
        createdAt: "2026-11-01T09:30:00Z",
        editedAt: null,
        deletedAt: null,
        canEdit: false,
        canDelete: false,
        ...overrides,
    };
}

/**
 * Mocks the comments.
 * @param items The comments.
 * @param canWrite Whether new ones are taken.
 * @returns The recorded calls.
 */
function mockComments(items: Schemas["DocumentCommentDto"][], canWrite = true) {
    return mockApi("get", "/api/v1/documents/{id}/comments", { comments: makePage(items, { pageSize: 10 }), canWrite });
}

describe("DocumentComments", () => {
    it("shows the comments with their authors, moments and marks", async () => {
        mockComments([
            makeComment({ editedAt: "2026-11-01T10:00:00Z" }),
            makeComment({ id: "c-2", body: null, deletedAt: "2026-11-01T11:00:00Z" }),
        ]);
        renderPage(<DocumentComments documentId="doc-1" />);

        expect(await screen.findByText("Перевірте додаток 2.")).toBeInTheDocument();
        expect(screen.getByText("(змінено)")).toHaveAttribute("title", "01.11.2026, 12:00");
        expect(screen.getByText("Коментар видалено.")).toBeInTheDocument();
        expect(screen.getAllByText("Начальник відділу")).toHaveLength(2);
        expect(screen.queryByRole("button", { name: "Змінити" })).not.toBeInTheDocument();
    });

    it("shows a new comment at once and reads the list again", async () => {
        const lists = mockComments([]);
        let answer: (response: Response) => void = () => undefined;
        const calls = mockApi("post", "/api/v1/documents/{id}/comments", () => new Promise<Response>((resolve) => (answer = resolve)));
        const { user } = renderPage(<DocumentComments documentId="doc-1" />);

        const field = await screen.findByRole("textbox", { name: "Новий коментар" });
        expect(screen.getByRole("button", { name: "Надіслати" })).toBeDisabled();
        await user.type(field, "  Погоджено  ");
        expect(screen.getByText("13 із 2000 символів")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Надіслати" }));

        expect(await screen.findByText("Погоджено")).toBeInTheDocument();
        expect(screen.getByText("Надсилання…")).toBeInTheDocument();
        expect(field).toHaveValue("");
        await waitFor(() => expect(calls[0]?.body).toEqual({ body: "Погоджено" }));
        answer(json({ id: "c-9" }, 201));

        await waitFor(() => expect(lists).toHaveLength(2));
        await waitFor(() => expect(screen.queryByText("Надсилання…")).not.toBeInTheDocument());
    });

    it("gives the text back when the comment was refused", async () => {
        mockComments([]);
        mockApi("post", "/api/v1/documents/{id}/comments", () => problem(409, "comments_closed", "Документ уже в архіві."));
        const { user } = renderPage(<DocumentComments documentId="doc-1" />);

        const field = await screen.findByRole("textbox", { name: "Новий коментар" });
        await user.type(field, "Погоджено");
        await user.click(screen.getByRole("button", { name: "Надіслати" }));

        expect(await screen.findByText("Документ уже в архіві.")).toBeInTheDocument();
        await waitFor(() => expect(field).toHaveValue("Погоджено"));
    });

    it("changes an own comment in its place", async () => {
        mockComments([makeComment({ canEdit: true, canDelete: true })]);
        const calls = mockApi("put", "/api/v1/documents/{id}/comments/{commentId}", 204);
        const { user } = renderPage(<DocumentComments documentId="doc-1" />);

        await user.click(await screen.findByRole("button", { name: "Змінити" }));
        const field = screen.getByRole("textbox", { name: "Текст коментаря" });
        expect(field).toHaveValue("Перевірте додаток 2.");
        await user.clear(field);
        await user.type(field, "Перевірте додаток 3.");
        await user.click(screen.getByRole("button", { name: "Зберегти" }));

        await waitFor(() => expect(calls).toHaveLength(1));
        expect(calls[0]?.path).toMatch(/\/documents\/doc-1\/comments\/c-1$/);
        expect(calls[0]?.body).toEqual({ body: "Перевірте додаток 3." });
        await waitFor(() => expect(screen.queryByRole("textbox", { name: "Текст коментаря" })).not.toBeInTheDocument());
    });

    it("deletes a comment only once the person confirms it", async () => {
        mockComments([makeComment({ canDelete: true })]);
        const calls = mockApi("delete", "/api/v1/documents/{id}/comments/{commentId}", 204);
        const { user } = renderPage(<DocumentComments documentId="doc-1" />);

        await user.click(await screen.findByRole("button", { name: "Видалити" }));
        const heading = await screen.findByRole("heading", { name: "Видалити коментар?" });
        expect(calls).toHaveLength(0);
        await user.click(within(heading.closest("dialog") as HTMLElement).getByRole("button", { name: "Видалити" }));

        await waitFor(() => expect(calls).toHaveLength(1));
        expect(await screen.findByText("Коментар видалено")).toBeInTheDocument();
    });

    it("keeps the comments of an archived document without a form", async () => {
        mockComments([makeComment()], false);
        renderPage(<DocumentComments documentId="doc-1" />);

        expect(await screen.findByText("Перевірте додаток 2.")).toBeInTheDocument();
        expect(screen.queryByRole("textbox")).not.toBeInTheDocument();
    });

    it("shows nothing for a draft without comments", async () => {
        const calls = mockComments([], false);
        renderPage(<DocumentComments documentId="doc-1" />);

        await waitFor(() => expect(calls).toHaveLength(1));
        await waitFor(() => expect(screen.queryByRole("heading", { name: "Коментарі" })).not.toBeInTheDocument());
    });

    it("leads on to the older comments, ten a page", async () => {
        const calls = mockApi("get", "/api/v1/documents/{id}/comments", {
            comments: makePage([makeComment()], { pageSize: 10, totalCount: 11 }),
            canWrite: true,
        });
        const { user } = renderPage(<DocumentComments documentId="doc-1" />);

        expect(await screen.findByText("1–10 з 11")).toBeInTheDocument();
        await user.click(screen.getByRole("link", { name: "Наступна сторінка" }));

        await waitFor(() => expect(calls.at(-1)?.query.get("page")).toBe("2"));
    });

    it("reads the comments again on demand", async () => {
        const calls = mockComments([makeComment()]);
        const { user } = renderPage(<DocumentComments documentId="doc-1" />);

        await user.click(await screen.findByRole("button", { name: "Оновити" }));

        await waitFor(() => expect(calls).toHaveLength(2));
    });

    it("keeps a comment the server did not change or delete, with its reason", async () => {
        mockComments([makeComment({ canEdit: true, canDelete: true })]);
        mockApi("put", "/api/v1/documents/{id}/comments/{commentId}", () => problem(409, "comments_closed", "Документ уже в архіві."));
        const removed = mockApi("delete", "/api/v1/documents/{id}/comments/{commentId}", () =>
            problem(404, "not_found", "Коментар не знайдено."),
        );
        const { user } = renderPage(<DocumentComments documentId="doc-1" />);

        await user.click(await screen.findByRole("button", { name: "Змінити" }));
        const field = screen.getByRole("textbox", { name: "Текст коментаря" });
        await user.type(field, " Терміново.{Control>}{Enter}{/Control}");
        expect(await screen.findByText("Документ уже в архіві.")).toBeInTheDocument();
        expect(field).toHaveValue("Перевірте додаток 2. Терміново.");
        await user.type(field, "{Escape}");
        expect(await screen.findByText("Перевірте додаток 2.")).toBeInTheDocument();

        const dialogs = async () => (await screen.findByRole("heading", { name: "Видалити коментар?" })).closest("dialog") as HTMLElement;
        await user.click(screen.getByRole("button", { name: "Видалити" }));
        await user.click(within(await dialogs()).getByRole("button", { name: "Скасувати" }));
        expect(removed).toHaveLength(0);
        await user.click(screen.getByRole("button", { name: "Видалити" }));
        await user.click(within(await dialogs()).getByRole("button", { name: "Видалити" }));

        expect(await screen.findByText("Коментар не знайдено.")).toBeInTheDocument();
    });
});
