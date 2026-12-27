import { useLingui } from "@lingui/react/macro";
import { SmilePlus } from "lucide-react";
import { useEffect, useLayoutEffect, useRef, useState } from "react";
import type { ReactionKind, ReactionSummaryDto } from "@/shared/api/schema";
import { reactions } from "@/shared/i18n/display";
import { pageWidth, shiftIntoWindow } from "@/shared/lib/keepInWindow";
import layout from "@/shared/styles/layout.module.css";
import { Icon } from "@/shared/ui/Icon";
import styles from "./ReactionBar.module.css";

/**
 * Props of {@link ReactionBar}.
 */
export interface ReactionBarProps {
    /** The reactions so far and the user's own. */
    readonly summary: ReactionSummaryDto;
    /** Whether the user may react (the article is published). */
    readonly canReact: boolean;
    /** Sets, changes or (the same emotion again) removes the user's reaction. */
    readonly onReact: (kind: ReactionKind) => Promise<void>;
    /** The small look of comments. */
    readonly compact?: boolean;
}

/**
 * Has an observer watch the size of every element of a list (a loop outside the component: the React Compiler skips a
 * component with one).
 * @param observer The observer.
 * @param elements The elements.
 */
function watchEach(observer: ResizeObserver, elements: HTMLCollection): void {
    for (const element of elements) {
        observer.observe(element);
    }
}

/**
 * The reactions to an article or a comment: one chip per emotion with its count, and a picker. One reaction per reader;
 * choosing the same one again removes it.
 * @param props The props.
 * @returns The bar.
 */
export function ReactionBar({ summary, canReact, onReact, compact }: ReactionBarProps) {
    const { t } = useLingui();
    const [open, setOpen] = useState(false);
    const [busy, setBusy] = useState(false);
    const picker = useRef<HTMLSpanElement>(null);
    const trigger = useRef<HTMLButtonElement>(null);
    const menu = useRef<HTMLSpanElement>(null);

    // The menu begins where its button does: beside a button near the right edge (a row of chips before it, a comment
    // deep in a branch) it is moved back into the window. Its own width is read, not its box: it grows as it appears.
    // The button moves under an open menu when the reactions change, when a chip before it gets another width (a count
    // with one more digit, a font that arrives) and when the row does, so the menu is placed again then.
    useLayoutEffect(() => {
        const panel = menu.current;
        const anchor = picker.current;
        if (!open || !panel || !anchor || panel.offsetWidth === 0) {
            return;
        }

        const place = () => {
            const shift = shiftIntoWindow(anchor.getBoundingClientRect().left, panel.offsetWidth, pageWidth());
            panel.style.translate = shift === 0 ? "" : `${shift}px 0`;
        };
        place();
        window.addEventListener("resize", place);
        const bar = anchor.parentElement;
        const sizes = typeof ResizeObserver === "function" ? new ResizeObserver(place) : null;
        if (sizes && bar) {
            sizes.observe(bar);
            watchEach(sizes, bar.children);
        }

        return () => {
            window.removeEventListener("resize", place);
            sizes?.disconnect();
        };
    }, [open, summary]);

    // A click elsewhere or Escape closes the picker; Escape gives the focus back to the button that opened it.
    useEffect(() => {
        if (!open) {
            return;
        }

        const close = (event: PointerEvent) => {
            if (!picker.current?.contains(event.target as Node)) {
                setOpen(false);
            }
        };
        const escape = (event: KeyboardEvent) => {
            if (event.key === "Escape") {
                setOpen(false);
                trigger.current?.focus();
            }
        };
        document.addEventListener("pointerdown", close);
        document.addEventListener("keydown", escape);
        return () => {
            document.removeEventListener("pointerdown", close);
            document.removeEventListener("keydown", escape);
        };
    }, [open]);

    /**
     * Sends a reaction.
     * @param kind The emotion.
     */
    async function react(kind: ReactionKind): Promise<void> {
        setOpen(false);
        setBusy(true);
        try {
            await onReact(kind);
        } finally {
            setBusy(false);
        }
    }

    return (
        <div className={[styles.reactions, compact && styles.compact].filter(Boolean).join(" ")}>
            {summary.counts.map((count) => {
                const reaction = reactions.find((item) => item.kind === count.kind);
                const name = reaction ? t(reaction.name) : count.kind;
                return (
                    <button
                        key={count.kind}
                        type="button"
                        className={styles.chip}
                        aria-pressed={summary.mine === count.kind}
                        disabled={!canReact || busy}
                        title={name}
                        onClick={() => void react(count.kind)}
                    >
                        <span className={styles.emoji} aria-hidden="true">
                            {reaction?.emoji}
                        </span>
                        <span className={layout.visuallyHidden}>{name}:</span>
                        <span>{count.count}</span>
                    </button>
                );
            })}
            {canReact && (
                <span ref={picker} className={styles.picker}>
                    <button
                        ref={trigger}
                        type="button"
                        className={styles.add}
                        aria-expanded={open}
                        disabled={busy}
                        title={t`Поставити реакцію`}
                        aria-label={t`Поставити реакцію`}
                        onClick={() => setOpen(!open)}
                    >
                        <Icon icon={SmilePlus} size="sm" />
                        {/* The visible words are the button's name, so a person who speaks to the computer can call it by them. */}
                        {!compact && summary.counts.length === 0 && <span>{t`Поставити реакцію`}</span>}
                    </button>
                    {open && (
                        <span ref={menu} className={styles.menu} role="menu">
                            {reactions.map((reaction) => (
                                <button
                                    key={reaction.kind}
                                    type="button"
                                    role="menuitemradio"
                                    className={styles.option}
                                    aria-checked={summary.mine === reaction.kind}
                                    title={t(reaction.name)}
                                    aria-label={t(reaction.name)}
                                    onClick={() => void react(reaction.kind)}
                                >
                                    {reaction.emoji}
                                </button>
                            ))}
                        </span>
                    )}
                </span>
            )}
        </div>
    );
}
