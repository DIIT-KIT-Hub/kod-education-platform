import { act, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { skipToken, useQuery } from "@tanstack/react-query";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { formatDate } from "@/shared/i18n/format";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { chatKeys, type ChatThread } from "@/features/chats/api/chatsApi";
import { chatId, makeMessage, makeMessagePage, maria, me, meRef } from "@/features/chats/testing/helpers";
import { MessageList } from "./MessageList";

vi.mock("@/shared/realtime/live", () => import("@/shared/realtime/fakeLive"));

/** The height of every row and of the window the list scrolls in (happy-dom lays nothing out). */
const rowHeight = 50;
/** The height of the scrolling window. */
const windowHeight = 400;
/** The gap the styles put between rows. */
const gap = 2;
/** Where each element is scrolled to. */
let scrolled = new WeakMap<Element, number>();

/**
 * Whether an element is the scrolling window of the list.
 * @param element The element.
 * @returns True for the log.
 */
function isLog(element: Element): boolean {
    return element.getAttribute("role") === "log";
}

beforeEach(() => {
    scrolled = new WeakMap();
    // A layout of the simplest kind: every row is as tall as the others, the window shows a fixed number of them, and the
    // page's height is the empty space the list leaves above and below the rows it holds, plus those rows.
    vi.spyOn(HTMLElement.prototype, "offsetHeight", "get").mockImplementation(function (this: HTMLElement) {
        return isLog(this) ? windowHeight : this.tagName === "LI" ? rowHeight : 0;
    });
    vi.spyOn(HTMLElement.prototype, "offsetWidth", "get").mockReturnValue(600);
    vi.spyOn(Element.prototype, "getBoundingClientRect").mockImplementation(function (this: Element) {
        const height = isLog(this) ? windowHeight : this.tagName === "LI" ? rowHeight : 0;
        return { x: 0, y: 0, top: 0, left: 0, right: 600, bottom: height, width: 600, height, toJSON: () => ({}) };
    });
    Object.defineProperty(HTMLElement.prototype, "clientHeight", { configurable: true, get: () => windowHeight });
    Object.defineProperty(HTMLElement.prototype, "scrollHeight", {
        configurable: true,
        get(this: HTMLElement) {
            const list = this.querySelector("ol");
            if (!list) {
                return 0;
            }

            return parseFloat(list.style.paddingTop || "0") + parseFloat(list.style.paddingBottom || "0") + list.children.length * (rowHeight + gap);
        },
    });
    Object.defineProperty(HTMLElement.prototype, "scrollTop", {
        configurable: true,
        get(this: HTMLElement) {
            return scrolled.get(this) ?? 0;
        },
        set(this: HTMLElement, value: number) {
            scrolled.set(this, value);
            queueMicrotask(() => this.dispatchEvent(new Event("scroll")));
        },
    });
    vi.spyOn(document, "hasFocus").mockReturnValue(true);
});

afterEach(() => {
    // Back to the prototype's own (happy-dom's) accessors.
    for (const name of ["clientHeight", "scrollHeight", "scrollTop"]) {
        Reflect.deleteProperty(HTMLElement.prototype, name);
    }

    vi.unstubAllGlobals();
    vi.restoreAllMocks();
});

/**
 * A moment some days before now.
 * @param days How many days ago.
 * @param minutes Minutes after the moment.
 * @returns The ISO moment.
 */
function daysAgo(days: number, minutes = 0): string {
    return new Date(Date.now() - days * 24 * 3600_000 + minutes * 60_000).toISOString();
}

/**
 * Props of {@link Cached}.
 */
interface CachedProps {
    /** The thread the cache starts with. */
    readonly initial: ChatThread;
    /** The kind of chat. */
    readonly kind: "Direct" | "Group";
    /** How far the other person read. */
    readonly peerRead: number;
    /** The "seen" callback. */
    readonly onSeen: (sequence: number) => void;
}

/**
 * The list over the thread in the query cache, as the conversation page shows it.
 * @param props The props.
 * @returns The list.
 */
function Cached({ initial, kind, peerRead, onSeen }: CachedProps) {
    const { data } = useQuery({ queryKey: chatKeys.thread(chatId), queryFn: skipToken, initialData: initial, staleTime: Infinity });
    return (
        <MessageList chatId={chatId} kind={kind} thread={data ?? initial} me={me.id} peerRead={peerRead} onSeen={onSeen} peerName="Марія" />
    );
}

/**
 * Renders the list of a conversation held in the query cache.
 * @param messages The loaded messages.
 * @param options The kind of chat, whether older messages exist and how far the other person read.
 * @returns The page, the "seen" callback and a way to change the thread.
 */
function renderList(
    messages: ReturnType<typeof makeMessage>[],
    options: { kind?: "Direct" | "Group"; hasOlder?: boolean; peerRead?: number } = {},
) {
    const onSeen = vi.fn();
    const { kind = "Direct", hasOlder = false, peerRead = 0 } = options;
    const page = renderPage(<Cached initial={{ messages, hasOlder }} kind={kind} peerRead={peerRead} onSeen={onSeen} />, {
        path: "/chats/:chatId",
        url: `/chats/${chatId}`,
        user: me,
    });

    /**
     * Replaces the thread in the cache.
     * @param next The new thread.
     */
    function update(next: ChatThread): void {
        page.queryClient.setQueryData<ChatThread>(chatKeys.thread(chatId), next);
    }

    return { page, onSeen, update };
}

/**
 * Gives the scrolling log a size: the list is taller than its window.
 * @param scrollTop Where it is scrolled to.
 * @returns The log.
 */
function scrolledTo(scrollTop: number): HTMLElement {
    const log = screen.getByRole("log", { name: "Повідомлення" });
    Object.defineProperty(log, "scrollHeight", { configurable: true, value: 1000 });
    Object.defineProperty(log, "clientHeight", { configurable: true, value: 200 });
    // happy-dom does not lay out, so its scrollTop ignores writes: a plain property stands in.
    Object.defineProperty(log, "scrollTop", { configurable: true, writable: true, value: scrollTop });
    fireEvent.scroll(log);
    return log;
}

/**
 * Makes a run of messages.
 * @param from The first number.
 * @param to The last number.
 * @returns The messages.
 */
function messagesFrom(from: number, to: number): ReturnType<typeof makeMessage>[] {
    return Array.from({ length: to - from + 1 }, (_, index) => makeMessage(from + index));
}

/**
 * The messages that are in the page, by number.
 * @returns The numbers shown in the texts.
 */
function shownNumbers(): number[] {
    return screen
        .queryAllByText(/^Повідомлення \d+$/)
        .map((element) => Number(/\d+/.exec(element.textContent)?.[0]))
        .sort((a, b) => a - b);
}

describe("MessageList", () => {
    it("separates the days, marks the start of the conversation and what the other person has seen", () => {
        renderList(
            [
                makeMessage(1, { createdAt: daysAgo(5), text: "Давнє", body: "<p>Давнє</p>" }),
                makeMessage(2, { createdAt: daysAgo(1), author: meRef, text: "Учорашнє", body: "<p>Учорашнє</p>" }),
                makeMessage(3, { createdAt: daysAgo(0), author: meRef, text: "Сьогоднішнє", body: "<p>Сьогоднішнє</p>" }),
                makeMessage(4, { createdAt: daysAgo(0, 1), author: meRef, text: "Ще одне", body: "<p>Ще одне</p>" }),
                makeMessage(5, { createdAt: daysAgo(0, 2), isHidden: true }),
            ],
            { peerRead: 3 },
        );

        expect(screen.getByText("Початок розмови")).toBeInTheDocument();
        expect(screen.getByText(formatDate(daysAgo(5)))).toBeInTheDocument();
        expect(screen.getByText("Учора")).toBeInTheDocument();
        expect(screen.getByText("Сьогодні")).toBeInTheDocument();
        expect(screen.getAllByText("Переглянуто")).toHaveLength(1);
        expect(screen.getByText("Сьогоднішнє").closest("li")).toHaveTextContent("Переглянуто");
        expect(screen.queryByText("Повідомлення 5")).not.toBeInTheDocument();
    });

    it("offers a jump to new messages while the user reads older ones and reports what they saw at the end", async () => {
        const { page, onSeen, update } = renderList([makeMessage(1), makeMessage(2)]);
        expect(onSeen).toHaveBeenLastCalledWith(2);
        const log = scrolledTo(0);
        onSeen.mockClear();

        update({ messages: [makeMessage(1), makeMessage(2), makeMessage(3, { author: maria })], hasOlder: false });
        const jump = await screen.findByRole("button", { name: "Нові повідомлення" });
        expect(onSeen).not.toHaveBeenCalled();

        log.scrollTo = vi.fn();
        await page.user.click(jump);
        expect(log.scrollTo).toHaveBeenCalledWith({ top: 1000, behavior: "smooth" });
        expect(screen.queryByRole("button", { name: "Нові повідомлення" })).not.toBeInTheDocument();

        fireEvent(window, new Event("focus"));
        expect(onSeen).toHaveBeenLastCalledWith(3);

        // Scrolled away and back to the end by hand.
        scrolledTo(0);
        update({ messages: [makeMessage(1), makeMessage(2), makeMessage(3), makeMessage(4)], hasOlder: false });
        expect(await screen.findByRole("button", { name: "Нові повідомлення" })).toBeInTheDocument();
        onSeen.mockClear();
        scrolledTo(800);
        expect(screen.queryByRole("button", { name: "Нові повідомлення" })).not.toBeInTheDocument();
        expect(onSeen).toHaveBeenLastCalledWith(4);

        // The user's own message always takes the list to the end.
        const own = scrolledTo(0);
        update({
            messages: [makeMessage(1), makeMessage(2), makeMessage(3), makeMessage(4), makeMessage(5, { author: meRef })],
            hasOlder: false,
        });
        await waitFor(() => expect(own.scrollTop).toBe(1000));
        expect(screen.queryByRole("button", { name: "Нові повідомлення" })).not.toBeInTheDocument();
    });

    it("edits an own message in place", async () => {
        const saved = mockApi(
            "put",
            "/api/v1/chats/{id}/messages/{messageId}",
            makeMessage(1, { author: meRef, text: "Нове", body: "<p>Нове</p>" }),
        );
        const { page } = renderList([makeMessage(1, { author: meRef })], { kind: "Group" });

        const message = screen.getByText("Повідомлення 1").closest("li") as HTMLElement;
        await page.user.click(within(message).getByRole("button", { name: "Змінити" }));
        expect(screen.getByRole("button", { name: "Зберегти" })).toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Зберегти" }));

        await waitFor(() => expect(saved).toHaveLength(1));
        expect(saved[0]?.body).toEqual({ body: "<p>Повідомлення 1</p>" });
        await waitFor(() => expect(screen.queryByRole("button", { name: "Зберегти" })).not.toBeInTheDocument());
    });
});

describe("MessageList of a long conversation", () => {
    it("opens at the end with only the rows near the window in the page", async () => {
        renderList(messagesFrom(1, 600));
        const log = screen.getByRole("log", { name: "Повідомлення" });

        await waitFor(() => expect(shownNumbers().at(-1)).toBe(600));
        const shown = shownNumbers();
        expect(shown.length).toBeLessThan(40);
        expect(shown.includes(1)).toBe(false);
        expect(within(log).getAllByRole("listitem").length).toBeLessThan(60);
        // The rest of the height is the space the rows would take, so the scrollbar is the conversation's.
        const list = log.querySelector("ol") as HTMLElement;
        expect(parseFloat(list.style.paddingTop)).toBeGreaterThan(1000);
    });

    it("tells assistive technology which item of how many each shown row is", async () => {
        renderList(messagesFrom(1, 600));

        await waitFor(() => expect(shownNumbers().at(-1)).toBe(600));
        const item = screen.getByText("Повідомлення 600").closest("li") as HTMLElement;
        const size = Number(item.getAttribute("aria-setsize"));
        // 600 messages (one day: one separator) between the first row and the space at the end.
        expect(size).toBe(600 + 1 + 1 + 1);
        expect(Number(item.getAttribute("aria-posinset"))).toBe(size - 1);
    });

    it("shows other messages when the user scrolls and follows them back to the end", async () => {
        renderList(messagesFrom(1, 600));
        await waitFor(() => expect(shownNumbers().at(-1)).toBe(600));
        const log = screen.getByRole("log", { name: "Повідомлення" });

        // Half way: what the user sees is now from the middle, and still a few dozen rows are in the page.
        act(() => {
            log.scrollTop = Math.round(log.scrollHeight / 2);
        });

        await waitFor(() => expect(shownNumbers().at(-1)).toBeLessThan(450));
        const shown = shownNumbers();
        expect(shown[0]).toBeGreaterThan(150);
        expect(shown.length).toBeLessThan(40);
        expect(screen.queryByText("Початок розмови")).not.toBeInTheDocument();
    });

    it("loads older messages when the top comes near and keeps the message the user was reading where it was", async () => {
        const older = messagesFrom(1, 40);
        const fetched = mockApi("get", "/api/v1/chats/{id}/messages", makeMessagePage(older));
        const { page } = renderList(messagesFrom(41, 140), { hasOlder: true });
        await waitFor(() => expect(shownNumbers().at(-1)).toBe(140));
        expect(fetched).toHaveLength(0);
        const log = screen.getByRole("log", { name: "Повідомлення" });

        // Up to the top: the first rows are shown, and the older messages are asked for.
        act(() => {
            log.scrollTop = 0;
        });
        await waitFor(() => expect(fetched).toHaveLength(1));
        expect(fetched[0]?.query.get("before")).toBe("41");
        await waitFor(() => expect(page.queryClient.getQueryData<ChatThread>(chatKeys.thread(chatId))?.messages).toHaveLength(140));

        // The place moved down by the rows that came in above: the message that was on top (41) is still in view.
        await waitFor(() => expect(log.scrollTop).toBeGreaterThanOrEqual(40 * rowHeight));
        expect(shownNumbers().includes(41)).toBe(true);
    });

    it("says it is the start only when no older messages exist", async () => {
        const { update } = renderList(messagesFrom(1, 5), { hasOlder: true });
        mockApi("get", "/api/v1/chats/{id}/messages", makeMessagePage([]));
        expect(screen.queryByText("Початок розмови")).not.toBeInTheDocument();

        update({ messages: messagesFrom(1, 5), hasOlder: false });

        expect(await screen.findByText("Початок розмови")).toBeInTheDocument();
    });

    it("keeps the message being edited in the page when it is scrolled far away", async () => {
        const { page } = renderList(messagesFrom(1, 80).map((message) => (message.sequence === 80 ? { ...message, author: meRef } : message)), {
            kind: "Group",
        });
        await waitFor(() => expect(shownNumbers().at(-1)).toBe(80));
        const message = screen.getByText("Повідомлення 80").closest("li") as HTMLElement;
        await page.user.click(within(message).getByRole("button", { name: "Змінити" }));
        const log = screen.getByRole("log", { name: "Повідомлення" });

        act(() => {
            log.scrollTop = 0;
        });

        await waitFor(() => expect(shownNumbers().includes(1)).toBe(true));
        expect(screen.getByRole("button", { name: "Зберегти" })).toBeInTheDocument();
    });
});
