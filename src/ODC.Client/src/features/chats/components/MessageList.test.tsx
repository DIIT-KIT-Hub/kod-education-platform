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

/** The virtualizer of the list last rendered, to compare where it places the rows with where the page draws them. */
const latest = vi.hoisted(() => ({ virtualizer: null as { getVirtualItems: () => readonly { index: number; start: number }[] } | null }));

vi.mock("@tanstack/react-virtual", async (importOriginal) => {
    const actual = await importOriginal<typeof import("@tanstack/react-virtual")>();
    return {
        ...actual,
        useVirtualizer: (...args: Parameters<typeof actual.useVirtualizer>) => {
            const virtualizer = actual.useVirtualizer(...args);
            latest.virtualizer = virtualizer;
            return virtualizer;
        },
    };
});

/** The height of every row and of the window the list scrolls in (happy-dom lays nothing out). */
const rowHeight = 50;
/** What the opened actions of a message add to the height of its row on a touch screen. */
const actionsHeight = 46;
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

/**
 * The height a child of the list takes in the stand-in layout: a row is as tall as the others, one with its actions open
 * taller by them, the empty space the list leaves for rows it does not draw is as tall as its style says.
 * @param element The child.
 * @returns The height in pixels.
 */
function heightOf(element: Element): number {
    if (element instanceof HTMLElement && element.style.height) {
        return parseFloat(element.style.height);
    }

    return element.hasAttribute("data-active") ? rowHeight + actionsHeight : rowHeight;
}

/**
 * Lets observed elements report their size once, as a browser's ResizeObserver does when it starts observing: the
 * virtualizer measures rows that come into view during a scroll only through it. Only the tests that compare where
 * rows are drawn with where the virtualizer placed them need it; it makes every scroll measure again, which slows
 * the scrolling tests down beyond their time under the full parallel run.
 * @returns Reports the sizes of the observed rows still in the page again, as a browser does when they change.
 */
function measureOnObserve(): () => void {
    const reports = new Map<Element, () => void>();
    vi.stubGlobal(
        "ResizeObserver",
        class {
            /**
             * Creates the observer.
             * @param callback What is told the sizes.
             */
            constructor(private readonly callback: ResizeObserverCallback) {}

            /**
             * Reports the size of an element.
             * @param target The element.
             */
            observe(target: Element): void {
                const report = () => {
                    const blockSize = isLog(target) ? windowHeight : target.tagName === "LI" ? heightOf(target) : 0;
                    this.callback([{ target, borderBoxSize: [{ blockSize, inlineSize: 600 }] } as unknown as ResizeObserverEntry], this);
                };
                if (target.tagName === "LI") {
                    reports.set(target, report);
                }

                queueMicrotask(report);
            }

            /** Stops observing an element. */
            unobserve(): void {}

            /** Stops observing every element. */
            disconnect(): void {}
        },
    );

    return () => {
        for (const [target, report] of reports) {
            if (target.isConnected) {
                report();
            }
        }
    };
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

            const rows = [...list.children].reduce((total, child) => total + heightOf(child) + gap, 0);
            return parseFloat(list.style.paddingTop || "0") + parseFloat(list.style.paddingBottom || "0") + rows;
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

/**
 * Where the stand-in layout draws each row of the list: the rows and the empty spaces flow one after another below the
 * list's top padding, a gap between every two.
 * @param log The scrolling log.
 * @returns The top of every row, by its index in the virtual list.
 */
function drawnAt(log: HTMLElement): Map<number, number> {
    const list = log.querySelector("ol") as HTMLElement;
    const offsets = new Map<number, number>();
    let top = parseFloat(list.style.paddingTop || "0");
    for (const child of list.children) {
        const index = child.getAttribute("data-index");
        if (index !== null) {
            offsets.set(Number(index), top);
        }

        top += heightOf(child) + gap;
    }

    return offsets;
}

/**
 * Where the virtualizer places the rows it asks the page to draw.
 * @returns The top of every row, by its index.
 */
function placedAt(): Map<number, number> {
    return new Map((latest.virtualizer?.getVirtualItems() ?? []).map((item) => [item.index, item.start]));
}

/**
 * What the list has announced to assistive technology, oldest first.
 * @returns The texts of its live region.
 */
function announced(): string[] {
    const log = screen.getByRole("log", { name: "Повідомлення" });
    const region = log.parentElement?.querySelector('[aria-live="polite"]');
    return [...(region?.children ?? [])].map((child) => child.textContent);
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

    it("stays where the user scrolled to near the end when a message there changes", async () => {
        const { update } = renderList(messagesFrom(1, 80));
        await waitFor(() => expect(shownNumbers().at(-1)).toBe(80));
        const log = screen.getByRole("log", { name: "Повідомлення" });
        act(() => {
            log.scrollTop = log.scrollHeight - windowHeight;
        });
        await waitFor(() => expect(shownNumbers().at(-1)).toBe(80));
        await act(() => new Promise((resolve) => setTimeout(resolve, 0)));

        const place = log.scrollTop - 40;
        act(() => {
            log.scrollTop = place;
        });
        await act(() => new Promise((resolve) => setTimeout(resolve, 0)));
        update({ messages: [...messagesFrom(1, 79), makeMessage(80, { text: "Змінене", body: "<p>Змінене</p>" })], hasOlder: false });

        expect(await screen.findByText("Змінене")).toBeInTheDocument();
        expect(log.scrollTop).toBe(place);
    });

    it("says it is the start only when no older messages exist", async () => {
        const { update } = renderList(messagesFrom(1, 5), { hasOlder: true });
        mockApi("get", "/api/v1/chats/{id}/messages", makeMessagePage([]));
        expect(screen.queryByText("Початок розмови")).not.toBeInTheDocument();

        update({ messages: messagesFrom(1, 5), hasOlder: false });

        expect(await screen.findByText("Початок розмови")).toBeInTheDocument();
    });

    it("keeps the message being edited in the page when it is scrolled far away", async () => {
        const { page } = renderList(
            messagesFrom(1, 80).map((message) => (message.sequence === 80 ? { ...message, author: meRef } : message)),
            {
                kind: "Group",
            },
        );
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

    it("draws the rows after the message being edited where they belong when that message is far above the window", async () => {
        measureOnObserve();
        // Review R6-Q02: the rows the list draws are not one run then (the edited one, a gap, the window), and the rows
        // after the gap must still stand where the virtualizer placed them.
        const { page } = renderList(
            messagesFrom(1, 80).map((message) => (message.sequence === 3 ? { ...message, author: meRef } : message)),
            {
                kind: "Group",
            },
        );
        await waitFor(() => expect(shownNumbers().at(-1)).toBe(80));
        const log = screen.getByRole("log", { name: "Повідомлення" });

        act(() => {
            log.scrollTop = 0;
        });
        await waitFor(() => expect(shownNumbers().includes(3)).toBe(true));
        const message = screen.getByText("Повідомлення 3").closest("li") as HTMLElement;
        await page.user.click(within(message).getByRole("button", { name: "Змінити" }));
        expect(screen.getByRole("button", { name: "Зберегти" })).toBeInTheDocument();

        // Back to the end: the edited message stays in the page, far above the window.
        act(() => {
            log.scrollTop = log.scrollHeight;
        });
        await waitFor(() => expect(shownNumbers().at(-1)).toBe(80));
        expect(screen.getByRole("button", { name: "Зберегти" })).toBeInTheDocument();
        const shown = shownNumbers();
        expect(shown[0]).toBe(3);
        expect(shown[1]).toBeGreaterThan(40);

        // Every row drawn stands where the virtualizer placed it, the window's rows after the gap included.
        await waitFor(() => {
            const placed = placedAt();
            const drawn = drawnAt(log);
            expect(placed.size).toBeGreaterThan(10);
            expect([...drawn.keys()]).toEqual([...placed.keys()]);
            for (const [index, start] of placed) {
                expect(drawn.get(index), `row ${index}`).toBeCloseTo(start, 3);
            }
        });
        // Nothing announces the empty space, and the rows still say their place.
        const spacer = log.querySelector("ol > li:not([data-index])");
        expect(spacer).toHaveAttribute("aria-hidden", "true");
        expect(screen.getByText("Повідомлення 80").closest("li")).toHaveAttribute("aria-posinset", String(80 + 2));
    });

    it("draws one run of rows without empty space between them while nothing is edited", async () => {
        measureOnObserve();
        renderList(messagesFrom(1, 80));
        await waitFor(() => expect(shownNumbers().at(-1)).toBe(80));
        const log = screen.getByRole("log", { name: "Повідомлення" });

        await waitFor(() => {
            const placed = placedAt();
            for (const [index, start] of placed) {
                expect(drawnAt(log).get(index), `row ${index}`).toBeCloseTo(start, 3);
            }
        });
        expect(log.querySelector("ol > li:not([data-index])")).toBeNull();
    });

    it("opens the actions of one message at a time and places the rows after it anew", async () => {
        const reportSizes = measureOnObserve();
        renderList(messagesFrom(1, 80));
        await waitFor(() => expect(shownNumbers().at(-1)).toBe(80));
        const log = screen.getByRole("log", { name: "Повідомлення" });

        /**
         * The row of a message.
         * @param number The number of the message.
         * @returns The list item.
         */
        function rowOf(number: number): HTMLElement {
            return screen.getByText(`Повідомлення ${number}`).closest("li") as HTMLElement;
        }

        /**
         * Expects a message to be the only one with its actions open, its row to have grown by them and every row to be
         * drawn where the virtualizer placed it.
         * @param number The number of the message.
         */
        async function expectOpen(number: number): Promise<void> {
            expect([...log.querySelectorAll("li[data-active]")]).toEqual([rowOf(number)]);
            act(reportSizes);
            await waitFor(() => {
                const placed = placedAt();
                const index = Number(rowOf(number).getAttribute("data-index"));
                expect((placed.get(index + 1) ?? 0) - (placed.get(index) ?? 0)).toBeCloseTo(rowHeight + actionsHeight + gap, 3);
                const drawn = drawnAt(log);
                for (const [row, start] of placed) {
                    expect(drawn.get(row), `row ${row}`).toBeCloseTo(start, 3);
                }
            });
            // The user was at the end and still is.
            await waitFor(() => expect(log.scrollTop).toBeGreaterThanOrEqual(log.scrollHeight - windowHeight));
        }

        fireEvent.click(within(rowOf(77)).getByRole("button", { name: "Дії з повідомленням" }));
        await expectOpen(77);

        // A tap on another message closes the first one.
        fireEvent.click(screen.getByText("Повідомлення 79"));
        await expectOpen(79);
    });

    it("announces each message that arrives once, and nothing when it opens or the user scrolls", async () => {
        // Review R6-Q02: rows the virtualizer mounts again while scrolling must not be read out as new.
        const { update } = renderList(messagesFrom(1, 80));
        await waitFor(() => expect(shownNumbers().at(-1)).toBe(80));
        const log = screen.getByRole("log", { name: "Повідомлення" });
        // The list itself is no live region: its rows come and go with the scroll.
        expect(log).toHaveAttribute("aria-live", "off");
        expect(announced()).toEqual([]);

        act(() => {
            log.scrollTop = 0;
        });
        await waitFor(() => expect(shownNumbers().includes(1)).toBe(true));
        act(() => {
            log.scrollTop = log.scrollHeight;
        });
        await waitFor(() => expect(shownNumbers().at(-1)).toBe(80));
        expect(announced()).toEqual([]);

        // Another person writes: read out once, with the author.
        update({ messages: messagesFrom(1, 81), hasOlder: false });
        await waitFor(() => expect(announced()).toEqual(["Коваленко Марія: Повідомлення 81"]));

        // Scrolling away and back mounts the rows again, and announces nothing more.
        act(() => {
            log.scrollTop = 0;
        });
        await waitFor(() => expect(shownNumbers().includes(1)).toBe(true));
        act(() => {
            log.scrollTop = log.scrollHeight;
        });
        await waitFor(() => expect(shownNumbers().at(-1)).toBe(81));
        expect(announced()).toEqual(["Коваленко Марія: Повідомлення 81"]);

        // An edit of a message, the user's own message and one still on its way are not news; two that come together are.
        update({
            messages: [
                ...messagesFrom(1, 80),
                makeMessage(81, { text: "Змінене", body: "<p>Змінене</p>" }),
                makeMessage(82, { author: meRef }),
                makeMessage(83, { attachments: [], text: "", body: "", isDeleted: true }),
                makeMessage(84, { kind: "System", event: "MemberLeft", text: "", body: "" }),
                { ...makeMessage(85, { author: meRef }), pending: { failed: false, files: [] } },
            ],
            hasOlder: false,
        });
        await waitFor(() =>
            expect(announced()).toEqual([
                "Коваленко Марія: Повідомлення 81",
                "Коваленко Марія: Повідомлення видалено",
                "Коваленко Марія залишає чат",
            ]),
        );
    });

    it("announces neither the older messages that load above nor a message hidden for oneself", async () => {
        const older = messagesFrom(1, 40);
        mockApi("get", "/api/v1/chats/{id}/messages", makeMessagePage(older));
        const { page, update } = renderList(messagesFrom(41, 140), { hasOlder: true });
        await waitFor(() => expect(shownNumbers().at(-1)).toBe(140));
        const log = screen.getByRole("log", { name: "Повідомлення" });

        act(() => {
            log.scrollTop = 0;
        });
        await waitFor(() => expect(page.queryClient.getQueryData<ChatThread>(chatKeys.thread(chatId))?.messages).toHaveLength(140));
        expect(announced()).toEqual([]);

        const loaded = page.queryClient.getQueryData<ChatThread>(chatKeys.thread(chatId))?.messages ?? [];
        update({
            messages: [
                ...loaded,
                makeMessage(141, { isHidden: true }),
                makeMessage(142, { attachments: [attachment(1), attachment(2)], text: "" }),
            ],
            hasOlder: false,
        });
        await waitFor(() => expect(announced()).toEqual(["Коваленко Марія: Вкладень: 2"]));
    });
});

/**
 * A file attached to a message.
 * @param number Its number.
 * @returns The attachment.
 */
function attachment(number: number): ReturnType<typeof makeMessage>["attachments"][number] {
    const id = `30000000-0000-7000-8000-${String(number).padStart(12, "0")}`;
    return {
        id,
        kind: "File",
        fileName: `Файл ${number}.pdf`,
        contentType: "application/pdf",
        size: 100,
        width: null,
        height: null,
        url: `/api/v1/chats/${chatId}/attachments/${id}`,
        thumbnailUrl: null,
    };
}
