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

/** The callbacks of the observers of the top of the list. */
let observed: IntersectionObserverCallback[] = [];

beforeEach(() => {
    observed = [];
    vi.stubGlobal(
        "IntersectionObserver",
        class {
            /**
             * Remembers the callback.
             * @param callback Told when the top comes into view.
             */
            constructor(callback: IntersectionObserverCallback) {
                observed.push(callback);
            }

            /** Starts watching (nothing to do). */
            observe(): void {}

            /** Stops watching (nothing to do). */
            disconnect(): void {}
        },
    );
    vi.spyOn(document, "hasFocus").mockReturnValue(true);
});

afterEach(() => {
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

    it("loads older messages when the top comes into view and keeps the place", async () => {
        const fetched = mockApi(
            "get",
            "/api/v1/chats/{id}/messages",
            makeMessagePage([makeMessage(1, { text: "Найстаріше", body: "<p>Найстаріше</p>" })]),
        );
        const { page } = renderList([makeMessage(2), makeMessage(3)], { hasOlder: true });
        expect(screen.queryByText("Початок розмови")).not.toBeInTheDocument();
        const log = scrolledTo(300);

        act(() => observed.at(-1)?.([{ isIntersecting: true } as IntersectionObserverEntry], {} as IntersectionObserver));
        await waitFor(() => expect(fetched).toHaveLength(1));
        expect(fetched[0]?.query.get("before")).toBe("2");
        await waitFor(() => expect(page.queryClient.getQueryData<ChatThread>(chatKeys.thread(chatId))?.hasOlder).toBe(false));

        expect(await screen.findByText("Найстаріше")).toBeInTheDocument();
        expect(screen.getByText("Початок розмови")).toBeInTheDocument();
        expect(log.scrollTop).toBeGreaterThanOrEqual(300);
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
