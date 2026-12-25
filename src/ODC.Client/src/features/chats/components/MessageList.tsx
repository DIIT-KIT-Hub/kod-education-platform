import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { defaultRangeExtractor, useVirtualizer, type Range, type VirtualItem } from "@tanstack/react-virtual";
import { ArrowDown } from "lucide-react";
import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, type ReactElement } from "react";
import type { ChatKind } from "@/shared/api/schema";
import { formatDate, kyivDay } from "@/shared/i18n/format";
import { scrollBehavior } from "@/shared/lib/motion";
import layout from "@/shared/styles/layout.module.css";
import { Icon } from "@/shared/ui/Icon";
import { loadOlder, type ChatMessage, type ChatThread } from "@/features/chats/api/chatsApi";
import { announcementText } from "@/features/chats/lib/display";
import { SkeletonMessages } from "@/shared/ui/Skeleton";
import styles from "./chats.module.css";
import { MessageItem, type MessageItemProps, type MessageRow } from "./MessageItem";

/**
 * How close (in pixels) to the end the list counts as "at the newest message".
 */
const bottomZone = 96;

/**
 * Messages of one author within this time are grouped (no repeated photo and name).
 */
const groupWindow = 5 * 60_000;

/**
 * The height assumed for a row that was never on screen (a message, a day separator): measured as soon as it is shown.
 */
const estimatedRow = { message: 72, day: 48, edge: 40 } as const;

/**
 * How many rows are kept beyond the visible ones on each side, so a scroll shows content at once.
 */
const overscan = 8;

/**
 * How many of the newest rows stand in while the window has no size (nothing is laid out yet or it is hidden).
 */
const fallbackRows = 40;

/**
 * The gap between two rows (the same as the grid's gap in the styles).
 */
const rowGap = 2;

/**
 * How long (in milliseconds) the list waits after older messages failed to load before it asks for them again.
 */
const olderRetryPause = 5000;

/**
 * How many of the latest announcements the live region keeps (older ones are dropped silently).
 */
const keptAnnouncements = 5;

/**
 * A message read out to assistive technology.
 */
interface Announcement {
    /** The message. */
    readonly id: string;
    /** What is read. */
    readonly text: string;
}

/**
 * Props of {@link MessageList}.
 */
export interface MessageListProps {
    /** The chat. */
    readonly chatId: string;
    /** The kind of the chat. */
    readonly kind: ChatKind;
    /** The loaded messages. */
    readonly thread: ChatThread;
    /** The current user. */
    readonly me: string;
    /** How far the other person of a one-to-one chat has read (for "seen"). */
    readonly peerRead: number;
    /** Called with the newest message number while the user sees the end of the conversation. */
    readonly onSeen: (sequence: number) => void;
    /** The name of the other person of a one-to-one chat (for "also delete for…"). */
    readonly peerName?: string;
}

/**
 * One row of the list: the start of the conversation (or the older messages loading), a day separator, a message or the
 * space at the end.
 */
type Row =
    | { readonly kind: "top"; readonly key: "top" }
    | { readonly kind: "day"; readonly key: string; readonly moment: string }
    | { readonly kind: "message"; readonly key: string; readonly message: ChatMessage; readonly compact: boolean }
    | { readonly kind: "end"; readonly key: "end" };

/**
 * Names the day of a separator: today, yesterday or the date.
 * @param moment The moment of the first message of the day.
 * @param today The label of today.
 * @param yesterday The label of yesterday.
 * @returns The label.
 */
function dayLabel(moment: string, today: string, yesterday: string): string {
    const now = new Date();
    const day = kyivDay(new Date(moment));
    if (day === kyivDay(now)) {
        return today;
    }

    return day === kyivDay(new Date(now.getTime() - 24 * 3600_000)) ? yesterday : formatDate(moment);
}

/**
 * The empty space the list leaves before each row it draws that does not follow the row drawn before it: the virtual
 * range is not always one run (the message being edited stays in the page while the window is elsewhere), and the rows
 * flow one after another below the list's top padding, so the rows the range skips take a spacer of their height.
 * The grid's gap stands on both sides of a spacer, so the spacer is the distance between the two rows less two gaps
 * (review R6-Q02).
 * @param items The rows the virtualizer asks for, in order of their index.
 * @returns The height of the spacer before a row, by the row's index.
 */
function spacersOf(items: readonly VirtualItem[]): Map<number, number> {
    const spacers = new Map<number, number>();
    items.forEach((item, position) => {
        const before = items[position - 1];
        if (before && item.index !== before.index + 1) {
            spacers.set(item.index, Math.max(0, item.start - before.end - 2 * rowGap));
        }
    });
    return spacers;
}

/**
 * The height assumed for a row that was never on screen.
 * @param row The row.
 * @returns The estimate in pixels.
 */
function estimate(row: Row | undefined): number {
    return estimatedRow[row?.kind === "day" ? "day" : row?.kind === "message" ? "message" : "edge"];
}

/**
 * Lays the messages out as rows: days separated, consecutive messages of one author grouped.
 * @param messages The messages to show, oldest first.
 * @returns The rows, between the top and the end.
 */
function rowsOf(messages: readonly ChatMessage[]): Row[] {
    const rows: Row[] = [{ kind: "top", key: "top" }];
    messages.forEach((message, index) => {
        const before = messages[index - 1];
        const newDay = !before || kyivDay(new Date(before.createdAt)) !== kyivDay(new Date(message.createdAt));
        if (newDay) {
            rows.push({ kind: "day", key: `day-${message.id}`, moment: message.createdAt });
        }

        const compact =
            !newDay &&
            before?.kind === "Text" &&
            message.kind === "Text" &&
            before.author.id === message.author.id &&
            new Date(message.createdAt).getTime() - new Date(before.createdAt).getTime() < groupWindow;
        rows.push({ kind: "message", key: message.id, message, compact });
    });
    rows.push({ kind: "end", key: "end" });
    return rows;
}

/**
 * Props of {@link ListedMessage}: those of the message, with setters that stay the same between renders and the place in
 * the list as plain values.
 */
interface ListedMessageProps extends Omit<MessageItemProps, "onEditing" | "onActive" | "row"> {
    /** Keeps the identifier of the message being edited (null for none). */
    readonly setEditing: (id: string | null) => void;
    /** Keeps the identifier of the message whose actions are open (null for none). */
    readonly setActive: (id: string | null) => void;
    /** Measures the row. */
    readonly measure: MessageRow["measure"];
    /** The index of the row. */
    readonly index: number;
    /** The number of rows. */
    readonly size: number;
}

/**
 * A message in the list. The compiler memoizes this component, unlike the list itself, so a scroll that brings other rows
 * renders none of the messages already shown.
 * @param props The props.
 * @returns The message.
 */
function ListedMessage({ setEditing, setActive, measure, index, size, ...message }: ListedMessageProps) {
    const id = message.message.id;
    return (
        <MessageItem
            {...message}
            onEditing={(on) => setEditing(on ? id : null)}
            onActive={(on) => setActive(on ? id : null)}
            row={{ measure, index, position: index + 1, size }}
        />
    );
}

/**
 * The scrolling list of a conversation, newest at the bottom: opens at the end, keeps the place when older messages
 * load above (they load when the top comes near), follows new messages while the user is at the end and otherwise offers
 * a jump to them. Days are separated, consecutive messages of one author grouped. Only the rows near the window are in
 * the page (the rest of the height is empty space, measured row by row as they are shown), so a conversation of any
 * length costs the same.
 * @param props The props.
 * @returns The list.
 */
export function MessageList({ chatId, kind, thread, me, peerRead, onSeen, peerName }: MessageListProps) {
    // The virtualizer is a mutable object that the compiler's memoization would freeze.
    "use no memo";

    const { t } = useLingui();
    const queryClient = useQueryClient();
    const scroller = useRef<HTMLDivElement>(null);
    const atBottom = useRef(true);
    // Whether the list holds to its very end as rows grow: not once the user scrolled up, however little.
    const held = useRef(true);
    const scrolledTo = useRef({ top: 0, height: 0 });
    const previous = useRef<{ first?: string; last?: string; anchor?: { key: string; offset: number } }>({});
    const [loadingOlder, setLoadingOlder] = useState(false);
    const [unseen, setUnseen] = useState(false);
    const [editing, setEditing] = useState<string | null>(null);
    // The message whose actions are open on a touch screen: one at a time, and still open when its row is mounted again.
    const [active, setActive] = useState<string | null>(null);
    const [freshId, setFreshId] = useState<string | null>(null);
    const [announcements, setAnnouncements] = useState<readonly Announcement[]>([]);
    // The newest message number known when the conversation opened or announced since (null before the first look):
    // only messages after it are news.
    const announcedUpTo = useRef<number | null>(null);
    // Messages the user deleted for themselves stay in the thread (the numbering has no gaps) but are not shown.
    // Memoized by hand, since the compiler leaves this component alone: a scroll renders it, and new rows would make the
    // virtualizer place every one of them again and the effect below take the list to the end.
    const messages = useMemo(() => thread.messages.filter((m) => !m.isHidden), [thread.messages]);
    const rows = useMemo(() => rowsOf(messages), [messages]);
    const keyOf = useCallback((index: number) => rows[index]?.key ?? index, [rows]);
    const newest = thread.messages.filter((m) => !m.pending).at(-1)?.sequence ?? 0;
    const everyoneLabel = kind === "Direct" && peerName ? t`Видалити також у співрозмовника: ${peerName}` : t`Видалити для всіх учасників`;
    const editingIndex = editing === null ? -1 : rows.findIndex((row) => row.key === editing);

    // The virtualizer is used as the library documents it; the component opts out of the compiler above.
    // eslint-disable-next-line react-hooks/incompatible-library
    const virtualizer = useVirtualizer({
        count: rows.length,
        getScrollElement: () => scroller.current,
        estimateSize: (index) => estimate(rows[index]),
        getItemKey: keyOf,
        // Opens at the end: the first rows drawn are the last ones (the top of a long conversation is never drawn, so
        // older messages are not asked for until the user goes there).
        initialOffset: () => rows.reduce((total, row) => total + estimate(row) + rowGap, 0),
        gap: rowGap,
        overscan,
        // The message being edited keeps its place (and its editor) while it is far off screen.
        rangeExtractor: (range: Range) => {
            const wanted = defaultRangeExtractor(range);
            return editingIndex >= 0 && !wanted.includes(editingIndex) ? [...wanted, editingIndex].sort((a, b) => a - b) : wanted;
        },
    });
    const measured = virtualizer.getVirtualItems();
    // Without a laid-out window (a hidden pane, a test environment) the virtualizer shows nothing: the newest rows stand in.
    const items: readonly { readonly index: number; readonly key: string | number | bigint }[] =
        measured.length > 0 ? measured : rows.map((row, index) => ({ index, key: row.key })).slice(-fallbackRows);
    const totalSize = virtualizer.getTotalSize();

    /**
     * Scrolls to the newest message.
     * @param smooth Whether to animate.
     */
    function toBottom(smooth: boolean): void {
        const element = scroller.current;
        element?.scrollTo({ top: element.scrollHeight, behavior: smooth ? scrollBehavior() : "auto" });
        atBottom.current = true;
        setUnseen(false);
    }

    /**
     * Reports the newest message as seen when the user looks at the end of the conversation.
     */
    function reportSeen(): void {
        if (atBottom.current && newest > 0 && document.visibilityState === "visible" && document.hasFocus()) {
            onSeen(newest);
        }
    }

    /**
     * Remembers the first message on screen and how far below the top of the window it is, so the place can be found
     * again after older messages are added above it.
     */
    function rememberAnchor(): void {
        const offset = virtualizer.scrollOffset ?? 0;
        const first = measured.find((item) => item.end > offset && rows[item.index]?.kind === "message");
        previous.current.anchor = first ? { key: String(first.key), offset: first.start - offset } : undefined;
    }

    // Keeps the place: at the end on opening, the same message where it was after older ones load, the end for new ones
    // and changed ones while the user is there.
    useLayoutEffect(() => {
        const element = scroller.current;
        if (!element) {
            return;
        }

        const first = messages[0]?.id;
        const last = messages.at(-1);
        const before = previous.current;
        if (before.first === undefined) {
            element.scrollTop = element.scrollHeight;
        } else if (first !== before.first && last?.id === before.last) {
            const anchorIndex = before.anchor ? rows.findIndex((row) => row.key === before.anchor?.key) : -1;
            const start = anchorIndex >= 0 ? virtualizer.getOffsetForIndex(anchorIndex, "start")?.[0] : undefined;
            if (before.anchor && start !== undefined) {
                element.scrollTop = start - before.anchor.offset;
            }
        } else if (last && last.id !== before.last) {
            if (atBottom.current || last.author.id === me) {
                element.scrollTop = element.scrollHeight;
                atBottom.current = true;
                held.current = true;
                setFreshId(last.id);
            } else {
                setUnseen(true);
            }
        } else if (held.current) {
            // An edit or a reaction changed the height: stay at the end.
            element.scrollTop = element.scrollHeight;
        }

        previous.current.first = first;
        previous.current.last = last?.id;
        // Only what the layout effect's own render knows: the window is read again after the scroll it causes.
        // The effect reads the rows and the virtualizer of the render that changed the messages: it is meant to run only then.
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [messages, me]);

    // Rows are measured as they are shown (images load, text wraps) and the window changes its height (the composer grows, a
    // keyboard opens): the end stays in view while the user is there.
    const windowHeight = virtualizer.scrollRect?.height;
    const laidOut = measured.length > 0;
    useLayoutEffect(() => {
        const element = scroller.current;
        if (element && held.current && previous.current.first !== undefined) {
            element.scrollTop = element.scrollHeight;
        }
    }, [totalSize, windowHeight, laidOut]);

    useEffect(() => {
        rememberAnchor();
    });

    // Reads out the messages of others that arrive while the conversation is open (review R6-Q02). The list itself is
    // no live region: the virtualizer mounts rows again whenever they scroll into view, and a live list read them all
    // out again. Older messages loading above, edits, the user's own messages and those still on their way are no news.
    useEffect(() => {
        const known = announcedUpTo.current;
        announcedUpTo.current = Math.max(known ?? 0, newest);
        if (known === null) {
            return;
        }

        const arrived = thread.messages.filter((m) => !m.pending && !m.isHidden && m.sequence > known && m.author.id !== me);
        if (arrived.length > 0) {
            const told = arrived.map((m) => ({ id: m.id, text: announcementText(m) }));
            setAnnouncements((current) => [...current, ...told].slice(-keptAnnouncements));
        }
    }, [thread.messages, newest, me]);

    useEffect(reportSeen);

    useEffect(() => {
        const again = () => reportSeen();
        document.addEventListener("visibilitychange", again);
        window.addEventListener("focus", again);
        return () => {
            document.removeEventListener("visibilitychange", again);
            window.removeEventListener("focus", again);
        };
    });

    // Loads older messages when the top of the list comes near.
    const topNear = items[0]?.index === 0;
    useEffect(() => {
        if (!topNear || !thread.hasOlder || loadingOlder) {
            return;
        }

        setLoadingOlder(true);
        void loadOlder(queryClient, chatId)
            // The top is still in sight after a failure: without a pause the next try would follow at once, and so on.
            .catch(() => new Promise<void>((resolve) => setTimeout(resolve, olderRetryPause)))
            .finally(() => setLoadingOlder(false));
    }, [topNear, chatId, queryClient, thread.hasOlder, loadingOlder]);

    // The last own message the other person of a one-to-one chat has read.
    const seenId =
        kind === "Direct" ? messages.filter((m) => !m.pending && m.author.id === me && m.sequence <= peerRead).at(-1)?.id : undefined;
    const today = t`Сьогодні`;
    const yesterday = t`Учора`;
    const lead = measured[0]?.start ?? 0;
    const trail = measured.length > 0 ? totalSize - (measured.at(-1)?.end ?? 0) : 0;

    const spacers = spacersOf(measured);

    /**
     * Draws one row of the list.
     * @param row The row.
     * @param place Its place in the list (measured by the virtualizer).
     * @returns The row's item.
     */
    function drawRow(row: Row, place: MessageRow): ReactElement {
        switch (row.kind) {
            case "top":
                return (
                    <li
                        key={row.key}
                        ref={place.measure}
                        data-index={place.index}
                        aria-posinset={place.position}
                        aria-setsize={place.size}
                        className={styles.topSentinel}
                    >
                        {loadingOlder && <SkeletonMessages count={2} className={styles.older} />}
                        {!thread.hasOlder && messages.length > 0 && <span>{t`Початок розмови`}</span>}
                    </li>
                );
            case "end":
                return (
                    <li
                        key={row.key}
                        ref={place.measure}
                        data-index={place.index}
                        aria-posinset={place.position}
                        aria-setsize={place.size}
                        aria-hidden="true"
                        className={styles.listEnd}
                    />
                );
            case "day":
                return (
                    <li
                        key={row.key}
                        ref={place.measure}
                        data-index={place.index}
                        aria-posinset={place.position}
                        aria-setsize={place.size}
                        className={styles.day}
                    >
                        <span>{dayLabel(row.moment, today, yesterday)}</span>
                    </li>
                );
            case "message":
                return (
                    <ListedMessage
                        key={row.key}
                        message={row.message}
                        me={me}
                        compact={row.compact}
                        showAuthor={kind === "Group"}
                        seen={row.message.id === seenId}
                        fresh={row.message.id === freshId}
                        editing={editing === row.message.id}
                        setEditing={setEditing}
                        active={active === row.message.id}
                        setActive={setActive}
                        everyoneLabel={everyoneLabel}
                        measure={place.measure}
                        index={place.index}
                        size={place.size}
                    />
                );
        }
    }

    return (
        <div className={styles.listWrap}>
            <div
                ref={scroller}
                className={styles.messages}
                role="log"
                // Not live (review R6-Q02): rows mounted again by a scroll were read out as new. New messages are
                // announced by the region below.
                aria-live="off"
                aria-label={t`Повідомлення`}
                tabIndex={0}
                onScroll={(event) => {
                    const element = event.currentTarget;
                    const { scrollTop, scrollHeight } = element;
                    const left = scrollHeight - scrollTop - element.clientHeight;
                    const wentUp = scrollTop < scrolledTo.current.top && scrollHeight === scrolledTo.current.height;
                    scrolledTo.current = { top: scrollTop, height: scrollHeight };
                    atBottom.current = left < bottomZone;
                    // Two pixels: a scaled screen may stop a fraction before the end.
                    held.current = left < 2 || (held.current && atBottom.current && !wentUp);
                    if (atBottom.current) {
                        setUnseen(false);
                        reportSeen();
                    }
                }}
            >
                <ol className={styles.messageList} style={{ paddingTop: lead, paddingBottom: trail }}>
                    {items.flatMap((item) => {
                        const row = rows[item.index];
                        if (!row) {
                            return [];
                        }

                        const drawn = drawRow(row, {
                            measure: virtualizer.measureElement,
                            index: item.index,
                            position: item.index + 1,
                            size: rows.length,
                        });
                        const spacer = spacers.get(item.index);
                        return spacer === undefined
                            ? [drawn]
                            : [
                                  <li key={`gap-${row.key}`} aria-hidden="true" className={styles.spacer} style={{ height: spacer }} />,
                                  drawn,
                              ];
                    })}
                </ol>
            </div>
            <div className={layout.visuallyHidden} aria-live="polite" aria-relevant="additions">
                {announcements.map((announcement) => (
                    <p key={announcement.id}>{announcement.text}</p>
                ))}
            </div>
            {unseen && (
                <button type="button" className={styles.jump} onClick={() => toBottom(true)}>
                    <Icon icon={ArrowDown} size="sm" />
                    {t`Нові повідомлення`}
                </button>
            )}
        </div>
    );
}
