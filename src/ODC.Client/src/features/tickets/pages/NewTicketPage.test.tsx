import { act, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { NewTicketPage } from "./NewTicketPage";

/**
 * Renders the form of a new request.
 * @returns The rendered page.
 */
function renderForm() {
    return renderPage(<NewTicketPage />, { path: "/requests/new" });
}

/**
 * The hidden file input of the attachment picker.
 * @returns The input.
 */
function fileInput(): HTMLInputElement {
    return document.querySelector('input[type="file"]') as HTMLInputElement;
}

/**
 * Asks the page like a browser whose tab is being closed.
 * @returns Whether the page wants the person to be asked first.
 */
function asksBeforeLeaving(): boolean {
    const event = new Event("beforeunload", { cancelable: true });
    act(() => void window.dispatchEvent(event));
    return event.defaultPrevented;
}

describe("NewTicketPage", () => {
    it("warns before a written text or an added file is lost, not before anything is written", async () => {
        const page = renderForm();
        expect(asksBeforeLeaving()).toBe(false);

        const subject = screen.getByRole("textbox", { name: /Тема/ });
        await page.user.type(subject, "  ");
        expect(asksBeforeLeaving()).toBe(false);
        await page.user.type(subject, "Немає доступу");
        expect(asksBeforeLeaving()).toBe(true);
        await page.user.clear(subject);
        expect(asksBeforeLeaving()).toBe(false);

        await page.user.upload(fileInput(), new File(["x"], "log.txt", { type: "text/plain" }));
        expect(asksBeforeLeaving()).toBe(true);
    });

    it("sends the chosen category, priority, texts and files and opens the new request", async () => {
        const calls = mockApi("post", "/api/v1/tickets", { id: "ticket-7" });
        const page = renderForm();

        await page.user.click(screen.getByRole("radio", { name: "Доступ і права" }));
        await page.user.type(screen.getByRole("textbox", { name: /Тема/ }), "  Немає доступу до реєстру  ");
        await page.user.type(screen.getByRole("textbox", { name: /Опис/ }), "Після входу розділ «Документи» порожній.");
        await page.user.click(screen.getByRole("radio", { name: "Високий" }));
        await page.user.upload(fileInput(), new File(["png"], "screen.png", { type: "image/png" }));
        expect(screen.getByText("screen.png")).toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Надіслати звернення" }));

        expect(await screen.findByText("Звернення надіслано")).toBeInTheDocument();
        expect(await navigatedTo()).toBe("/requests/ticket-7");
        expect(screen.queryByRole("heading", { name: "Вийти без збереження?" })).not.toBeInTheDocument();
        const form = calls[0]?.body as FormData;
        expect(form.get("category")).toBe("Access");
        expect(form.get("priority")).toBe("High");
        expect(form.get("subject")).toBe("Немає доступу до реєстру");
        expect(form.get("description")).toBe("Після входу розділ «Документи» порожній.");
        expect((form.getAll("files") as File[]).map((file) => file.name)).toEqual(["screen.png"]);
        expect(calls[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
    });

    it("starts with a bug of normal priority", () => {
        renderForm();

        expect(screen.getByRole("radio", { name: "Помилка" })).toBeChecked();
        const priorities = within(screen.getByRole("radiogroup", { name: "Пріоритет" }));
        expect(priorities.getAllByRole("radio")).toHaveLength(4);
        expect(priorities.getByRole("radio", { name: "Звичайний" })).toBeChecked();
    });

    it("asks for a subject and a longer description without sending anything", async () => {
        const calls = mockApi("post", "/api/v1/tickets", { id: "never" });
        const page = renderForm();

        await page.user.type(screen.getByRole("textbox", { name: /Опис/ }), "Коротко");
        await page.user.click(screen.getByRole("button", { name: "Надіслати звернення" }));

        expect(await screen.findByText("Вкажіть тему.")).toBeInTheDocument();
        expect(screen.getByText("Опишіть звернення докладніше.")).toBeInTheDocument();
        expect(screen.getByRole("textbox", { name: /Тема/ })).toHaveAttribute("aria-invalid", "true");
        expect(calls).toHaveLength(0);

        // An empty description was never begun: it is not asked to be longer.
        await page.user.clear(screen.getByRole("textbox", { name: /Опис/ }));
        expect(await screen.findByText("Опишіть звернення.")).toBeInTheDocument();
        expect(screen.queryByText("Опишіть звернення докладніше.")).not.toBeInTheDocument();
    });

    it("does not count spaces as a subject", async () => {
        const page = renderForm();

        await page.user.type(screen.getByRole("textbox", { name: /Тема/ }), "     ");
        await page.user.click(screen.getByRole("button", { name: "Надіслати звернення" }));

        expect(await screen.findByText("Вкажіть тему.")).toBeInTheDocument();
    });

    it("refuses a file of a forbidden type with a warning", async () => {
        renderForm();
        fireEvent.change(fileInput(), { target: { files: [new File(["MZ"], "setup.exe", { type: "application/octet-stream" })] } });

        expect(await screen.findByText("Файли такого типу не підтримуються: «setup.exe».")).toBeInTheDocument();
        expect(screen.queryByText("setup.exe")).not.toBeInTheDocument();
    });

    it("refuses more than ten files", async () => {
        const page = renderForm();
        const files = Array.from({ length: 11 }, (_, index) => new File(["x"], `note-${index}.txt`, { type: "text/plain" }));

        await page.user.upload(fileInput(), files);

        expect(await screen.findByText("Можна додати не більше 10 файлів.")).toBeInTheDocument();
        expect(screen.queryByText("note-0.txt")).not.toBeInTheDocument();
    });

    it("removes an attached file", async () => {
        const page = renderForm();

        await page.user.upload(fileInput(), new File(["x"], "log.txt", { type: "text/plain" }));
        await page.user.click(screen.getByRole("button", { name: "Прибрати файл log.txt" }));

        expect(screen.queryByText("log.txt")).not.toBeInTheDocument();
    });

    it("keeps the form and reports the server's refusal", async () => {
        mockApi("post", "/api/v1/tickets", () => problem(400, "validation", "Файл «a.zip» більший за 25 МБ."));
        const page = renderForm();

        await page.user.type(screen.getByRole("textbox", { name: /Тема/ }), "Тема");
        await page.user.type(screen.getByRole("textbox", { name: /Опис/ }), "Достатньо довгий опис.");
        await page.user.click(screen.getByRole("button", { name: "Надіслати звернення" }));

        expect(await screen.findByText("Файл «a.zip» більший за 25 МБ.")).toBeInTheDocument();
        await waitFor(() => expect(screen.getByRole("button", { name: "Надіслати звернення" })).toBeEnabled());
        expect(screen.getByRole("textbox", { name: /Тема/ })).toHaveValue("Тема");
    });
});
