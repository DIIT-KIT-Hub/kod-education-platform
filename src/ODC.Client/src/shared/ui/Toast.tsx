import { useLingui } from "@lingui/react/macro";
import { CircleAlert, CircleCheck, Info, TriangleAlert, X, type LucideIcon } from "lucide-react";
import { useEffect, useRef, useSyncExternalStore, type CSSProperties, type FocusEvent } from "react";
import { createPortal } from "react-dom";
import { Icon } from "./Icon";
import styles from "./Toast.module.css";

/**
 * What a notification reports: a finished action, a failure, something to watch out for, or news.
 */
export type ToastTone = "success" | "error" | "warning" | "info";

/**
 * A way on from a notification, for an outcome that waits elsewhere (a file made in the background).
 */
export interface ToastAction {
    /** The label of the button. */
    readonly label: string;
    /** Called by the press; the notification leaves with it. */
    readonly run: () => void;
}

/**
 * Options of {@link toast}.
 */
export interface ToastOptions {
    /** What the notification reports (a finished action by default). */
    readonly tone?: ToastTone;
    /** A button that leads on; such a notification stays longer. The same way must exist on a page too. */
    readonly action?: ToastAction;
}

/**
 * A short notification.
 */
interface ToastMessage {
    /** The identifier. */
    readonly id: number;
    /** The text. */
    readonly text: string;
    /** What it reports. */
    readonly tone: ToastTone;
    /** The way on. */
    readonly action: ToastAction | undefined;
    /** How long it stays, in milliseconds. */
    readonly duration: number;
    /** Whether it is fading out. */
    readonly leaving: boolean;
}

/**
 * The time a notification still has.
 */
interface Timing {
    /** How long it stays in all, in milliseconds. */
    readonly duration: number;
    /** What was left of that when its time last began to run. */
    remaining: number;
    /** When its time last began to run; null while it is held. */
    since: number | null;
    /** The timer that takes it away. */
    timer: ReturnType<typeof setTimeout> | undefined;
}

/** How long a notification stays, in milliseconds; failures stay longer so they can be read. */
const durations: Record<ToastTone, number> = { success: 4500, info: 5000, warning: 6500, error: 7500 };

/** How long a notification with a button stays at least: it is read, then reached for. */
const durationWithAction = 12_000;

/** The icons of the tones. */
const icons: Record<ToastTone, LucideIcon> = { success: CircleCheck, error: CircleAlert, warning: TriangleAlert, info: Info };

/** How long the fade-out takes. */
const leavingFor = 220;

/** The least a notification stays after the pointer or the focus left it. */
const leastAfterHold = 1500;

let toasts: readonly ToastMessage[] = [];
let nextId = 1;
const listeners = new Set<() => void>();

/** The time each notification still has. */
const timings = new Map<number, Timing>();

/** Whether the pointer or the focus is on the notifications: nothing leaves while somebody reads or reaches for it. */
let held = false;

/**
 * The open modal dialog on top, null when there is none. Such a dialog makes everything outside it inert, so the
 * notifications are drawn inside it: their close buttons must work there too.
 */
let host: HTMLElement | null = null;

/**
 * Tells the region that something changed.
 */
function notify(): void {
    listeners.forEach((listener) => listener());
}

/**
 * Replaces the notifications and tells the region.
 * @param next The new list.
 */
function update(next: readonly ToastMessage[]): void {
    toasts = next;
    if (next.length === 0) {
        // A notification closed under the pointer tells nobody that the pointer left.
        held = false;
    }

    notify();
}

/**
 * Finds the open modal dialog on top.
 * @returns The dialog, or null.
 */
function topModal(): HTMLElement | null {
    try {
        const open = document.querySelectorAll<HTMLElement>("dialog:modal");
        return open.item(open.length - 1);
    } catch {
        // A browser that does not know the selector has no such dialogs either.
        return null;
    }
}

/**
 * Looks again which modal dialog is on top; called by whatever opens or closes one ({@link Dialog} does), since a
 * dialog taken out of the page tells nobody.
 */
export function modalsChanged(): void {
    const next = topModal();
    if (next !== host) {
        host = next;
        notify();
    }
}

/**
 * Starts the time of a notification, unless the notifications are held.
 * @param id The notification.
 */
function run(id: number): void {
    const timing = timings.get(id);
    if (!timing || held || timing.since !== null) {
        return;
    }

    timing.since = Date.now();
    timing.timer = setTimeout(() => dismiss(id), timing.remaining);
}

/**
 * Stops the time of every notification: the pointer or the focus is on them.
 */
function hold(): void {
    if (held) {
        return;
    }

    held = true;
    const now = Date.now();
    for (const timing of timings.values()) {
        if (timing.since !== null) {
            clearTimeout(timing.timer);
            timing.remaining = Math.max(0, timing.remaining - (now - timing.since));
            timing.since = null;
        }
    }
}

/**
 * Lets the time of the notifications run again, each with a moment to finish reading.
 */
function release(): void {
    if (!held) {
        return;
    }

    held = false;
    for (const [id, timing] of timings) {
        timing.remaining = Math.max(timing.remaining, leastAfterHold);
        run(id);
    }
}

/**
 * How much of its time a notification has used, for the line that runs out under it.
 * @param id The notification.
 * @returns The time in milliseconds; null for a notification that is leaving.
 */
function elapsedOf(id: number): number | null {
    const timing = timings.get(id);
    if (!timing) {
        return null;
    }

    const running = timing.since === null ? 0 : Date.now() - timing.since;
    return Math.max(0, timing.duration - timing.remaining + running);
}

/**
 * Fades a notification out and removes it.
 * @param id The notification.
 */
function dismiss(id: number): void {
    if (!toasts.some((item) => item.id === id && !item.leaving)) {
        return;
    }

    clearTimeout(timings.get(id)?.timer);
    timings.delete(id);
    update(toasts.map((item) => (item.id === id ? { ...item, leaving: true } : item)));
    setTimeout(() => update(toasts.filter((item) => item.id !== id)), leavingFor);
}

/**
 * Shows a notification at the bottom of the screen for a few seconds. Every outcome of an action (saved, deleted,
 * failed) and every failed load is reported this way, not by a message on the page. A message that is already shown is
 * not shown twice. It stays while the pointer or the focus is on the notifications.
 * @param text The text (already translated).
 * @param options What it reports.
 */
export function toast(text: string, options: ToastOptions = {}): void {
    const tone = options.tone ?? "success";
    // The same message is not stacked (several loads failing at once for the same reason).
    if (toasts.some((item) => item.text === text && item.tone === tone && !item.leaving)) {
        return;
    }

    const id = nextId++;
    const duration = options.action ? Math.max(durations[tone], durationWithAction) : durations[tone];
    host = topModal();
    timings.set(id, { duration, remaining: duration, since: null, timer: undefined });
    update([...toasts, { id, text, tone, action: options.action, duration, leaving: false }]);
    run(id);
}

/**
 * Removes every notification at once (a new test starts with an empty screen).
 */
export function clearToasts(): void {
    timings.forEach((timing) => clearTimeout(timing.timer));
    timings.clear();
    update([]);
}

/**
 * Subscribes to the notifications and to the modal dialogs of the page.
 * @param listener Called on every change.
 * @returns The unsubscribe function.
 */
function subscribe(listener: () => void): () => void {
    listeners.add(listener);
    // Neither event bubbles: the capture phase hears the dialogs that are still in the page.
    document.addEventListener("toggle", modalsChanged, true);
    document.addEventListener("close", modalsChanged, true);
    return () => {
        listeners.delete(listener);
        if (listeners.size === 0) {
            document.removeEventListener("toggle", modalsChanged, true);
            document.removeEventListener("close", modalsChanged, true);
        }
    };
}

/**
 * Lets the time run again once the focus left the notifications.
 * @param event The blur of something inside the region.
 */
function releaseAfterBlur(event: FocusEvent<HTMLElement>): void {
    if (!(event.relatedTarget instanceof Node) || !event.currentTarget.contains(event.relatedTarget)) {
        release();
    }
}

/**
 * The place where notifications appear; rendered once by the application root. Failures and warnings are announced at
 * once (role="alert"), the rest politely. The region is a popover in the top layer, so notifications also show above
 * modal dialogs (an error of an action in a dialog); a new one raises it above a dialog opened since. While a modal
 * dialog is open the region stands inside it: outside, the dialog would make its buttons inert.
 * @returns The region.
 */
export function ToastRegion() {
    const { t } = useLingui();
    const items = useSyncExternalStore(subscribe, () => toasts);
    const modal = useSyncExternalStore(subscribe, () => (host?.isConnected ? host : null));
    const region = useRef<HTMLDivElement>(null);
    const newest = items.at(-1)?.id ?? 0;

    useEffect(() => {
        const element = region.current;
        // The dialog the region stands in may have left the page with the change that raised the notification: the region is
        // drawn anew in the page then, and this runs again. A popover outside the page cannot be shown, and the browser's
        // exception would take the whole page away.
        if (!element?.isConnected) {
            return;
        }

        const open = element.matches(":popover-open");
        if (newest === 0) {
            if (open) {
                element.hidePopover();
            }

            return;
        }

        // Showing again puts the region on top of the top layer; only needed when a modal dialog may cover it.
        if (open && modal) {
            element.hidePopover();
        }

        if (!element.matches(":popover-open")) {
            element.showPopover();
        }
    }, [newest, modal]);

    return createPortal(
        <div
            ref={region}
            className={styles.region}
            popover="manual"
            aria-live="polite"
            onPointerEnter={hold}
            onPointerLeave={release}
            onFocus={hold}
            onBlur={releaseAfterBlur}
        >
            {items.map((item) => (
                <div
                    key={item.id}
                    className={styles.toast}
                    data-tone={item.tone}
                    data-leaving={item.leaving || undefined}
                    role={item.tone === "error" || item.tone === "warning" ? "alert" : "status"}
                    style={{ "--_duration": `${item.duration}ms` } as CSSProperties}
                    ref={(element) => {
                        // Drawn anew in another place (a dialog opened or closed), the line goes on from where it was.
                        const elapsed = elapsedOf(item.id);
                        if (element && elapsed !== null) {
                            element.style.setProperty("--_elapsed", `${elapsed}ms`);
                        }
                    }}
                >
                    <span className={styles.icon}>
                        <Icon icon={icons[item.tone]} />
                    </span>
                    <span className={styles.text}>{item.text}</span>
                    {item.action && (
                        <button
                            type="button"
                            className={styles.action}
                            onClick={() => {
                                item.action?.run();
                                dismiss(item.id);
                            }}
                        >
                            {item.action.label}
                        </button>
                    )}
                    <button type="button" className={styles.close} aria-label={t`Закрити`} onClick={() => dismiss(item.id)}>
                        <Icon icon={X} size="sm" />
                    </button>
                </div>
            ))}
        </div>,
        modal ?? document.body,
    );
}
