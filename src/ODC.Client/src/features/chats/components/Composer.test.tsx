import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import { useState } from "react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { draftOf, forgetDrafts } from "@/shared/lib/messageDrafts";
import { sendLive } from "@/shared/realtime/fakeLive";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { chatId, makeFile, makeMessage, makeMessagePage, me } from "@/features/chats/testing/helpers";
import { Composer } from "./Composer";

vi.mock("@/shared/realtime/live", () => import("@/shared/realtime/fakeLive"));

/**
 * Renders the composer of a chat whose thread is already loaded.
 * @returns The rendered page.
 */
function renderComposer() {
    const page = renderPage(<Composer chatId={chatId} />, { path: "/chats/:chatId", url: `/chats/${chatId}`, user: me });
    page.queryClient.setQueryData(["chats", "thread", chatId], { messages: [], hasMore: false, lastSequence: 0 });
    return page;
}

/**
 * The editor of the message.
 * @returns The editable element.
 */
function editor(): HTMLElement {
    return screen.getByRole("textbox", { name: "Повідомлення" });
}

/**
 * The hidden file input of the composer.
 * @returns The input.
 */
function fileInput(): HTMLInputElement {
    return document.querySelector('input[type="file"]') as HTMLInputElement;
}

/** Another chat of the user. */
const otherChatId = "20000000-0000-7000-8000-000000000099";

/**
 * Two chats with one composer at a time, as the conversation page shows them.
 * @returns The composer of the open chat and the button that opens the other one.
 */
function TwoChats() {
    const [open, setOpen] = useState(chatId);
    return (
        <>
            <button type="button" onClick={() => setOpen((current) => (current === chatId ? otherChatId : chatId))}>
                Інший чат
            </button>
            <Composer key={open} chatId={open} />
        </>
    );
}

/**
 * Makes the page believe it runs on a touch screen without a mouse.
 */
function onTouchScreen(): void {
    vi.spyOn(window, "matchMedia").mockImplementation(
        (query: string) =>
            ({
                matches: query === "(hover: none) and (pointer: coarse)",
                media: query,
                addEventListener: () => undefined,
                removeEventListener: () => undefined,
            }) as unknown as MediaQueryList,
    );
}

afterEach(() => {
    forgetDrafts();
    vi.restoreAllMocks();
});

describe("Composer", () => {
    it("is empty at first and cannot send nothing", () => {
        renderComposer();

        expect(screen.getByRole("button", { name: "Надіслати" })).toBeDisabled();
    });

    it("sends the typed text with a client id and the CSRF header, then clears the editor", async () => {
        const calls = mockApi("post", "/api/v1/chats/{id}/messages", makeMessage(1));
        const page = renderComposer();

        await page.user.click(editor());
        await page.user.keyboard("Привіт, колего");
        await page.user.click(screen.getByRole("button", { name: "Надіслати" }));

        await waitFor(() => expect(calls).toHaveLength(1));
        const form = calls[0]?.body as FormData;
        // A simulated click in happy-dom sometimes lands before the paragraph and leaves an empty one first.
        expect(form.get("body")).toMatch(/^(<p><\/p>)?<p>Привіт, колего<\/p>$/);
        expect(form.get("clientId")).toMatch(/^[0-9a-f-]{36}$/);
        expect(calls[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
        await waitFor(() => expect(editor()).toHaveTextContent(""));
    });

    it("tells the others the user is typing", async () => {
        sendLive.mockClear();
        const page = renderComposer();

        await page.user.click(editor());
        await page.user.keyboard("П");

        expect(sendLive).toHaveBeenCalledWith("Typing", chatId);
    });

    it("sends a file without text", async () => {
        const calls = mockApi("post", "/api/v1/chats/{id}/messages", makeMessage(1));
        const page = renderComposer();

        fireEvent.change(fileInput(), { target: { files: [makeFile("act.pdf")] } });
        expect(await screen.findByText("act.pdf")).toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Надіслати" }));

        await waitFor(() => expect(calls).toHaveLength(1));
        const form = calls[0]?.body as FormData;
        // The empty body may be dropped by the test multipart parser; either way there is no text.
        expect(form.get("body") ?? "").toBe("");
        // An ASCII name: the test multipart parser reads non-ASCII file names as Latin-1.
        expect((form.getAll("files") as File[]).map((file) => file.name)).toEqual(["act.pdf"]);
    });

    it("removes a picked file", async () => {
        const page = renderComposer();

        fireEvent.change(fileInput(), { target: { files: [makeFile("акт.pdf")] } });
        await page.user.click(await screen.findByRole("button", { name: "Прибрати: акт.pdf" }));

        expect(screen.queryByText("акт.pdf")).not.toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Надіслати" })).toBeDisabled();
    });

    it("refuses forbidden types, oversized files and too many files", async () => {
        renderComposer();

        fireEvent.change(fileInput(), { target: { files: [makeFile("run.exe")] } });
        expect(await screen.findByText("Файли такого типу не можна надсилати в чат: run.exe")).toBeInTheDocument();

        fireEvent.change(fileInput(), { target: { files: [makeFile("big.pdf", 26 * 1024 * 1024)] } });
        expect(await screen.findByText("Файл «big.pdf» більший за 25 МБ.")).toBeInTheDocument();

        fireEvent.change(fileInput(), { target: { files: Array.from({ length: 11 }, (_, index) => makeFile(`f${index}.pdf`)) } });
        expect(await screen.findByText("До повідомлення можна додати не більше 10 файлів.")).toBeInTheDocument();

        fireEvent.change(fileInput(), {
            target: {
                files: [makeFile("a.pdf", 24 * 1024 * 1024), makeFile("b.pdf", 24 * 1024 * 1024), makeFile("c.pdf", 24 * 1024 * 1024)],
            },
        });
        expect(await screen.findByText("Файли одного повідомлення не можуть бути більшими за 50 МБ разом.")).toBeInTheDocument();
        expect(screen.queryByText("a.pdf")).not.toBeInTheDocument();
    });

    it("keeps a failed message in the thread and reports it", async () => {
        mockApi("post", "/api/v1/chats/{id}/messages", () => problem(400, "validation", "Чат закрито."));
        const page = renderComposer();

        await page.user.click(editor());
        await page.user.keyboard("Не дійде");
        await page.user.click(screen.getByRole("button", { name: "Надіслати" }));

        expect(await screen.findByText("Чат закрито.")).toBeInTheDocument();
        const thread = page.queryClient.getQueryData<ReturnType<typeof makeMessagePage>>(["chats", "thread", chatId]);
        expect(thread?.messages.map((message) => message.text)).toContain("Не дійде");
    });

    it("sends with Enter, keeps Shift+Enter as a new line and sends with Ctrl+Enter while formatting", async () => {
        const calls = mockApi("post", "/api/v1/chats/{id}/messages", makeMessage(1));
        const page = renderComposer();

        await page.user.click(editor());
        await page.user.keyboard("Рядок{Shift>}{Enter}{/Shift}");
        expect(calls).toHaveLength(0);
        await page.user.keyboard("{Enter}");
        await waitFor(() => expect(calls).toHaveLength(1));

        await page.user.click(screen.getByRole("button", { name: "Форматування" }));
        expect(screen.getByText("Ctrl+Enter — надіслати, Enter — новий рядок")).toBeInTheDocument();
        await page.user.click(editor());
        await page.user.keyboard("Перший{Enter}Другий");
        expect(calls).toHaveLength(1);
        await page.user.keyboard("{Control>}{Enter}{/Control}");
        await waitFor(() => expect(calls).toHaveLength(2));
        expect((calls[1]?.body as FormData).get("body")).toMatch(/<p>Перший<\/p><p>Другий<\/p>$/);

        await page.user.click(screen.getByRole("button", { name: "Сховати форматування" }));
        expect(screen.queryByRole("toolbar", { name: "Форматування" })).not.toBeInTheDocument();
    });

    it("starts a new line with Enter on a touch screen, where only the button sends", async () => {
        onTouchScreen();
        const calls = mockApi("post", "/api/v1/chats/{id}/messages", makeMessage(1));
        const page = renderComposer();

        await page.user.click(editor());
        await page.user.keyboard("Перший{Enter}Другий");
        expect(calls).toHaveLength(0);
        await page.user.click(screen.getByRole("button", { name: "Надіслати" }));

        await waitFor(() => expect(calls).toHaveLength(1));
        expect((calls[0]?.body as FormData).get("body")).toMatch(/<p>Перший<\/p><p>Другий<\/p>$/);

        // The hint speaks of keys a screen keyboard does not have.
        await page.user.click(screen.getByRole("button", { name: "Форматування" }));
        expect(screen.queryByText("Ctrl+Enter — надіслати, Enter — новий рядок")).not.toBeInTheDocument();
    });

    it("keeps an unsent text while another chat is open", async () => {
        const page = renderPage(<TwoChats />, { path: "/chats/:chatId", url: `/chats/${chatId}`, user: me });
        await page.user.click(editor());
        await page.user.keyboard("Недописане");

        await page.user.click(screen.getByRole("button", { name: "Інший чат" }));
        expect(editor()).toHaveTextContent("");
        expect(screen.getByRole("button", { name: "Надіслати" })).toBeDisabled();

        await page.user.click(screen.getByRole("button", { name: "Інший чат" }));
        expect(editor()).toHaveTextContent("Недописане");
        expect(screen.getByRole("button", { name: "Надіслати" })).toBeEnabled();
    });

    it("leaves no draft of a message that was sent", async () => {
        const calls = mockApi("post", "/api/v1/chats/{id}/messages", makeMessage(1));
        const page = renderComposer();
        await page.user.click(editor());
        await page.user.keyboard("Готово");
        expect(draftOf(me.id, chatId)).toContain("Готово");

        await page.user.click(screen.getByRole("button", { name: "Надіслати" }));

        await waitFor(() => expect(calls).toHaveLength(1));
        expect(draftOf(me.id, chatId)).toBe("");
    });

    it("does not mix an edited message with the draft of the chat", async () => {
        const page = renderPage(<Composer chatId={chatId} editing={{ html: "<p>Старий</p>", save: vi.fn(), cancel: vi.fn() }} />, {
            path: "/chats/:chatId",
            url: `/chats/${chatId}`,
            user: me,
        });

        await page.user.click(editor());
        await page.user.keyboard(" і новий");

        expect(draftOf(me.id, chatId)).toBe("");
    });

    it("formats the text with the bar", async () => {
        const calls = mockApi("post", "/api/v1/chats/{id}/messages", makeMessage(1));
        const page = renderComposer();
        await page.user.click(screen.getByRole("button", { name: "Форматування" }));
        const bar = screen.getByRole("toolbar", { name: "Форматування" });

        await page.user.click(editor());
        await page.user.keyboard("Важливо{Control>}a{/Control}");
        // Inline code takes every other mark away, so it goes on and off first.
        await page.user.click(within(bar).getByRole("button", { name: "Код у рядку" }));
        expect(within(bar).getByRole("button", { name: "Код у рядку" })).toHaveAttribute("aria-pressed", "true");
        await page.user.click(within(bar).getByRole("button", { name: "Код у рядку" }));
        for (const name of ["Жирний", "Курсив", "Підкреслений", "Закреслений"]) {
            await page.user.click(within(bar).getByRole("button", { name }));
            expect(within(bar).getByRole("button", { name })).toHaveAttribute("aria-pressed", "true");
        }
        await page.user.click(within(bar).getByRole("button", { name: "Маркований список" }));
        await page.user.keyboard("{Control>}{Enter}{/Control}");

        await waitFor(() => expect(calls).toHaveLength(1));
        const body = String((calls[0]?.body as FormData).get("body"));
        // Under load the click into the editor may leave an empty paragraph (here an empty item) before the typed one.
        expect(body).toMatch(/^<ul>(<li><p><\/p><\/li>)?<li><p><strong><em><s><u>Важливо<\/u><\/s><\/em><\/strong><\/p><\/li><\/ul>/);

        // The blocks, each on an empty editor.
        for (const [name, element] of [
            ["Нумерований список", "ol"],
            ["Цитата", "blockquote"],
            ["Блок коду", "pre"],
        ] as const) {
            await page.user.click(editor());
            await page.user.keyboard("{Control>}a{/Control}{Backspace}");
            await page.user.click(within(bar).getByRole("button", { name }));
            expect(editor().querySelector(element)).not.toBeNull();
        }
    });

    it("adds a link to the selected text, completes its address and takes it away again", async () => {
        const page = renderComposer();
        await page.user.click(screen.getByRole("button", { name: "Форматування" }));
        await page.user.click(editor());
        await page.user.keyboard("Сайт{Control>}a{/Control}");

        await page.user.click(screen.getByRole("button", { name: "Посилання" }));
        await page.user.click(screen.getByRole("button", { name: "Скасувати" }));
        expect(screen.queryByRole("textbox", { name: "Адреса посилання" })).not.toBeInTheDocument();

        await page.user.click(screen.getByRole("button", { name: "Посилання" }));
        await page.user.type(screen.getByRole("textbox", { name: "Адреса посилання" }), "example.com");
        await page.user.click(screen.getByRole("button", { name: "Додати" }));
        expect(editor().querySelector("a")).toHaveAttribute("href", "https://example.com");
        expect(screen.queryByRole("textbox", { name: "Адреса посилання" })).not.toBeInTheDocument();

        // An address with its scheme stays as it is; an empty one removes the link.
        await page.user.click(screen.getByRole("button", { name: "Прибрати посилання" }));
        expect(editor().querySelector("a")).toBeNull();
        await page.user.keyboard("{Control>}a{/Control}");
        await page.user.click(screen.getByRole("button", { name: "Посилання" }));
        await page.user.type(screen.getByRole("textbox", { name: "Адреса посилання" }), "mailto:info@odc.local{Enter}");
        expect(editor().querySelector("a")).toHaveAttribute("href", "mailto:info@odc.local");
        await page.user.keyboard("{Control>}a{/Control}");
        await page.user.click(screen.getByRole("button", { name: "Прибрати посилання" }));
        await page.user.click(screen.getByRole("button", { name: "Посилання" }));
        await page.user.click(screen.getByRole("button", { name: "Додати" }));
        expect(editor().querySelector("a")).toBeNull();
    });

    it("takes files pasted into the editor", async () => {
        renderComposer();

        // (A drop needs the editor to place it by coordinates, which happy-dom cannot lay out.)
        fireEvent.paste(editor(), { clipboardData: { files: [makeFile("paste.pdf")], getData: () => "", types: ["Files"] } });
        expect(await screen.findByText("paste.pdf")).toBeInTheDocument();
        expect(screen.getByRole("list", { name: "Вкладення" }).children).toHaveLength(1);
    });

    it("edits a message: saves the new text, keeps an empty one from being saved and reports a failure", async () => {
        const save = vi.fn().mockRejectedValueOnce(new Error("offline")).mockResolvedValue(undefined);
        const cancel = vi.fn();
        const page = renderPage(<Composer chatId={chatId} editing={{ html: "<p>Старий текст</p>", save, cancel }} />, {
            path: "/chats/:chatId",
            url: `/chats/${chatId}`,
            user: me,
        });
        expect(editor()).toHaveTextContent("Старий текст");
        expect(fileInput()).toBeNull();
        expect(screen.queryByRole("button", { name: "Додати файли" })).not.toBeInTheDocument();

        // Files are not added to an edited message.
        fireEvent.paste(editor(), { clipboardData: { files: [makeFile("paste.pdf")], getData: () => "", types: ["Files"] } });
        expect(screen.queryByText("paste.pdf")).not.toBeInTheDocument();

        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));
        expect(await screen.findByText("Не вдалося зберегти повідомлення. Спробуйте ще раз.")).toBeInTheDocument();
        await page.user.click(editor());
        await page.user.keyboard("{Enter}");
        await waitFor(() => expect(save).toHaveBeenCalledTimes(2));
        expect(save).toHaveBeenLastCalledWith(expect.stringContaining("Старий текст"));

        await page.user.click(editor());
        await page.user.keyboard("{Control>}a{/Control}{Backspace}");
        expect(screen.getByRole("button", { name: "Зберегти" })).toBeDisabled();
        await page.user.keyboard("{Enter}");
        expect(save).toHaveBeenCalledTimes(2);

        await page.user.click(screen.getByRole("button", { name: "Скасувати" }));
        expect(cancel).toHaveBeenCalledOnce();
    });
});
