import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makeUser, makeUserRef, type Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { TicketPage } from "./TicketPage";

/** The signed-in handler. */
const me = makeUser();

/** The author of the request. */
const author = makeUserRef({ id: "author-1", fullName: "Коваленко Марія" });

/**
 * A request as the server returns it.
 * @param overrides Changed fields.
 * @returns The request.
 */
function makeTicket(overrides: Partial<Schemas["TicketDetailsDto"]> = {}): Schemas["TicketDetailsDto"] {
    return {
        id: "ticket-1",
        number: 17,
        subject: "Не відкривається документ",
        category: "Bug",
        priority: "High",
        status: "New",
        author,
        authorPosition: "Бухгалтер",
        authorEmail: "maria@example.com",
        assignee: null,
        createdAt: "2026-11-02T08:00:00Z",
        lastActivityAt: "2026-11-02T09:00:00Z",
        description: null,
        hasEarlier: false,
        messages: [
            {
                id: "m-1",
                kind: "Comment",
                author,
                fromAuthor: true,
                body: "Після натискання нічого не відбувається.",
                status: null,
                createdAt: "2026-11-02T08:00:00Z",
                attachments: [],
            },
            {
                id: "m-2",
                kind: "StatusChanged",
                author: makeUserRef({ id: me.id, fullName: me.fullName }),
                fromAuthor: false,
                body: "",
                status: "InProgress",
                createdAt: "2026-11-02T08:30:00Z",
                attachments: [],
            },
            {
                id: "m-3",
                kind: "Assigned",
                author: makeUserRef({ id: me.id, fullName: me.fullName }),
                fromAuthor: false,
                body: "",
                status: null,
                createdAt: "2026-11-02T08:31:00Z",
                attachments: [],
            },
        ],
        isMine: false,
        canManage: true,
        canReply: true,
        canClose: true,
        ...overrides,
    };
}

/**
 * Renders the card of a request.
 * @param ticket The request.
 * @returns The rendered page.
 */
function renderTicket(ticket: Schemas["TicketDetailsDto"] = makeTicket()) {
    mockApi("get", "/api/v1/tickets/{id}", ticket);
    mockApi("get", "/api/v1/tickets/handlers", [
        makeUserRef({ id: me.id, fullName: me.fullName }),
        makeUserRef({ id: "h-2", fullName: "Бондар Олег" }),
    ]);
    return renderPage(<TicketPage />, { path: "/requests/:id", url: `/requests/${ticket.id}`, user: me });
}

/**
 * Chooses an option of the custom drop-down list.
 * @param page The rendered page.
 * @param name The list label.
 * @param option The option text.
 */
async function choose(page: ReturnType<typeof renderTicket>, name: string, option: string) {
    const combobox = screen.getByRole("combobox", { name });
    await page.user.click(combobox);
    const listbox = document.getElementById(combobox.getAttribute("aria-controls") ?? "");
    await page.user.click(within(listbox as HTMLElement).getByRole("option", { name: option }));
}

describe("TicketPage", () => {
    it("shows the thread, the details and the history notes of a request", async () => {
        renderTicket();

        expect(await screen.findByRole("heading", { name: "Не відкривається документ" })).toBeInTheDocument();
        expect(screen.getByText("Після натискання нічого не відбувається.")).toBeInTheDocument();
        expect(screen.getByText("Опис звернення")).toBeInTheDocument();
        expect(screen.getByText("Статус змінено на «У роботі»")).toBeInTheDocument();
        expect(screen.getByText("Виконавця знято")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "maria@example.com" })).toHaveAttribute("href", "mailto:maria@example.com");
        expect(screen.getByRole("combobox", { name: "Виконавець" })).toHaveTextContent("Не призначено");
    });

    it("names the category and the moment of creation once, and the last change only when there was one", async () => {
        const untouched = makeTicket({ isMine: true, canManage: false, lastActivityAt: "2026-11-02T08:00:00Z" });
        const page = renderTicket(untouched);

        expect(await screen.findByText(/^Помилка · 02\.11\.2026/)).toBeInTheDocument();
        expect(screen.getAllByText(/№ 17/)).toHaveLength(1);
        expect(screen.queryByText("Категорія")).not.toBeInTheDocument();
        expect(screen.queryByText("Створено")).not.toBeInTheDocument();
        expect(screen.getByText("Пріоритет")).toBeInTheDocument();
        expect(screen.queryByText("Остання зміна")).not.toBeInTheDocument();

        page.unmount();
        renderTicket(makeTicket({ isMine: true, canManage: false }));
        expect(await screen.findByText("Остання зміна")).toBeInTheDocument();
    });

    it("puts the work of a handler above the details", async () => {
        renderTicket();

        const work = await screen.findByRole("heading", { name: "Опрацювання" });
        const details = screen.getByRole("heading", { name: "Відомості" });
        expect(work.compareDocumentPosition(details) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    });

    it("leads a handler back to the administration list", async () => {
        renderTicket();

        expect(await screen.findByRole("link", { name: "Адміністрування" })).toHaveAttribute("href", "/admin");
    });

    it("leads the author back to their own requests and offers to close it", async () => {
        renderTicket(makeTicket({ isMine: true, canManage: false }));

        expect(await screen.findByRole("link", { name: "Підтримка" })).toHaveAttribute("href", "/requests");
        expect(screen.queryByText("Опрацювання")).not.toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Закрити звернення" })).toBeInTheDocument();
    });

    it("sends a trimmed reply with the CSRF header and clears the box", async () => {
        const calls = mockApi("post", "/api/v1/tickets/{id}/messages", { id: "m-4" });
        const page = renderTicket();

        const box = await screen.findByRole("textbox", { name: "Повідомлення" });
        expect(screen.getByRole("button", { name: "Надіслати" })).toBeDisabled();
        await page.user.type(box, "  Перевіряємо  ");
        await page.user.click(screen.getByRole("button", { name: "Надіслати" }));

        await waitFor(() => expect(calls).toHaveLength(1));
        expect((calls[0]?.body as FormData).get("body")).toBe("Перевіряємо");
        expect(calls[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
        await waitFor(() => expect(box).toHaveValue(""));
    });

    it("asks before a reply that was not sent is lost, and not once it was sent", async () => {
        mockApi("post", "/api/v1/tickets/{id}/messages", { id: "m-4" });
        const page = renderTicket();
        const box = await screen.findByRole("textbox", { name: "Повідомлення" });
        await page.user.type(box, "Перевіряємо");

        await page.user.click(screen.getByRole("link", { name: "Адміністрування" }));
        const heading = await screen.findByRole("heading", { name: "Вийти без збереження?" });
        await page.user.click(within(heading.closest("dialog") as HTMLElement).getByRole("button", { name: "Скасувати" }));
        expect(box).toHaveValue("Перевіряємо");

        await page.user.click(screen.getByRole("button", { name: "Надіслати" }));
        await waitFor(() => expect(box).toHaveValue(""));
        await page.user.click(screen.getByRole("link", { name: "Адміністрування" }));
        expect(await navigatedTo()).toBe("/admin");
    });

    it("sends a reply with Ctrl+Enter", async () => {
        const calls = mockApi("post", "/api/v1/tickets/{id}/messages", { id: "m-4" });
        const page = renderTicket();

        await page.user.type(await screen.findByRole("textbox", { name: "Повідомлення" }), "Готово{Control>}{Enter}{/Control}");

        await waitFor(() => expect(calls).toHaveLength(1));
    });

    it("keeps the reply when it could not be sent", async () => {
        mockApi("post", "/api/v1/tickets/{id}/messages", () => problem(400, "validation", "Звернення закрито."));
        const page = renderTicket();

        const box = await screen.findByRole("textbox", { name: "Повідомлення" });
        await page.user.type(box, "Ще питання");
        await page.user.click(screen.getByRole("button", { name: "Надіслати" }));

        expect(await screen.findByText("Звернення закрито.")).toBeInTheDocument();
        expect(box).toHaveValue("Ще питання");
    });

    it("explains that a closed request takes no replies", async () => {
        renderTicket(makeTicket({ status: "Closed", canReply: false }));

        expect(await screen.findByText(/Звернення закрито: відповісти на нього не можна/)).toBeInTheDocument();
        expect(screen.queryByRole("textbox", { name: "Повідомлення" })).not.toBeInTheDocument();
    });

    it("lets a handler change the state, the assignee, the category and the priority", async () => {
        const status = mockApi("put", "/api/v1/tickets/{id}/status");
        const assignee = mockApi("put", "/api/v1/tickets/{id}/assignee");
        let finish = () => {};
        const held = new Promise<Response>((resolve) => {
            finish = () => resolve(new Response(null, { status: 204 }));
        });
        let changes = 0;
        const classification = mockApi("put", "/api/v1/tickets/{id}/classification", () => {
            changes++;
            return changes === 1 ? held : new Response(null, { status: 204 });
        });
        const page = renderTicket();
        await screen.findByText("Опрацювання");

        await choose(page, "Статус", "Вирішено");
        await waitFor(() => expect(status[0]?.body).toEqual({ status: "Resolved" }));

        await choose(page, "Виконавець", "Бондар Олег");
        await waitFor(() => expect(assignee[0]?.body).toEqual({ assigneeId: "h-2" }));

        await choose(page, "Категорія", "Доступ і права");
        await waitFor(() => expect(classification[0]?.body).toEqual({ category: "Access", priority: "High" }));

        // The first change is still under way: the second one carries it along instead of taking it back.
        await choose(page, "Пріоритет", "Критичний");
        await waitFor(() => expect(classification[1]?.body).toEqual({ category: "Access", priority: "Critical" }));
        finish();
    });

    it("lets a handler take a request and hides the button once it is theirs", async () => {
        const assignee = mockApi("put", "/api/v1/tickets/{id}/assignee");
        const page = renderTicket();

        // The only one, beside the title: a phone shows it before the history.
        await page.user.click(await screen.findByRole("button", { name: "Взяти собі" }));
        await waitFor(() => expect(assignee[0]?.body).toEqual({ assigneeId: me.id }));

        page.unmount();
        renderTicket(makeTicket({ assignee: makeUserRef({ id: me.id, fullName: me.fullName }) }));
        await screen.findByText("Опрацювання");
        expect(screen.queryByRole("button", { name: "Взяти собі" })).not.toBeInTheDocument();
    });

    it("reports a refused change", async () => {
        mockApi("put", "/api/v1/tickets/{id}/status", () => problem(400, "validation", "Неможливий перехід статусу."));
        const page = renderTicket();
        await screen.findByText("Опрацювання");

        await choose(page, "Статус", "Закрито");

        expect(await screen.findByText("Неможливий перехід статусу.")).toBeInTheDocument();
    });

    it("closes the author's own request after confirmation", async () => {
        const status = mockApi("put", "/api/v1/tickets/{id}/status");
        const page = renderTicket(makeTicket({ isMine: true, canManage: false }));

        await page.user.click(await screen.findByRole("button", { name: "Закрити звернення" }));
        const heading = await screen.findByRole("heading", { name: "Закрити звернення?" });
        // The dialog also has a close button with the same name; the action comes last.
        await page.user.click(
            within(heading.closest("dialog") as HTMLElement)
                .getAllByRole("button", { name: "Закрити" })
                .at(-1) as HTMLElement,
        );

        await waitFor(() => expect(status[0]?.body).toEqual({ status: "Closed" }));
        expect(await screen.findByText("Звернення закрито")).toBeInTheDocument();
    });

    it("does not close the request when the confirmation is cancelled", async () => {
        const status = mockApi("put", "/api/v1/tickets/{id}/status");
        const page = renderTicket(makeTicket({ isMine: true, canManage: false }));

        await page.user.click(await screen.findByRole("button", { name: "Закрити звернення" }));
        const heading = await screen.findByRole("heading", { name: "Закрити звернення?" });
        await page.user.click(within(heading.closest("dialog") as HTMLElement).getByRole("button", { name: "Скасувати" }));

        expect(status).toHaveLength(0);
    });

    it("says that a request that does not exist or is out of reach is not found and keeps the way back", async () => {
        mockApi("get", "/api/v1/tickets/{id}", () => problem(404, "not_found", "Звернення не знайдено."));
        renderPage(<TicketPage />, { path: "/requests/:id", url: "/requests/missing" });

        expect(await screen.findByText("Звернення не знайдено")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До звернень" })).toHaveAttribute("href", "/requests");
        expect(screen.queryByRole("alert")).not.toBeInTheDocument();
        expect(screen.getByRole("heading", { level: 1, name: "Звернення до підтримки" })).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Підтримка" })).toHaveAttribute("href", "/requests");
    });

    it("shows the description of a long request first and loads the earlier messages on demand", async () => {
        const ticket = makeTicket();
        const [description, ...newest] = ticket.messages;
        const earlier = mockApi("get", "/api/v1/tickets/{id}/messages", {
            messages: [description, { ...description, id: "m-old", body: "Давнє повідомлення" }],
            hasEarlier: false,
        } as Schemas["TicketHistoryDto"]);
        const page = renderTicket(makeTicket({ description: description ?? null, messages: newest, hasEarlier: true }));

        expect(await screen.findByText("Після натискання нічого не відбувається.")).toBeInTheDocument();
        expect(screen.queryByText("Давнє повідомлення")).not.toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Показати раніші повідомлення" }));

        expect(await screen.findByText("Давнє повідомлення")).toBeInTheDocument();
        expect(earlier[0]?.query.get("before")).toBe("m-2");
        expect(screen.getAllByText("Після натискання нічого не відбувається.")).toHaveLength(1);
        expect(screen.queryByRole("button", { name: "Показати раніші повідомлення" })).not.toBeInTheDocument();
    });
});
