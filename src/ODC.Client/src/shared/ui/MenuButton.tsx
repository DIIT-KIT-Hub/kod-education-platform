import { ChevronDown, type LucideIcon } from "lucide-react";
import { useEffect, useId, useRef, useState, type FocusEvent, type KeyboardEvent } from "react";
import { pageWidth, windowMargin } from "@/shared/lib/keepInWindow";
import { Button } from "./Button";
import { Icon } from "./Icon";
import styles from "./MenuButton.module.css";

/** The space between the button and its menu, in pixels. */
const gap = 6;

/**
 * An action of a {@link MenuButton}.
 */
export interface MenuAction<T extends string> {
    /** What is chosen. */
    readonly value: T;
    /** The name. */
    readonly label: string;
    /** One line that says what it is for. */
    readonly hint?: string;
    /** The icon. */
    readonly icon: LucideIcon;
}

/**
 * Props of {@link MenuButton}.
 */
export interface MenuButtonProps<T extends string> {
    /** The label of the button. */
    readonly label: string;
    /** The icon of the button. */
    readonly icon: LucideIcon;
    /** The accessible name of the menu. */
    readonly menuLabel: string;
    /** The actions. */
    readonly actions: readonly MenuAction<T>[];
    /** Whether a chosen action runs: the button waits. */
    readonly busy?: boolean;
    /** Whether there is nothing to do now. */
    readonly disabled?: boolean | undefined;
    /** Runs the chosen action. */
    readonly onChoose: (value: T) => void;
}

/**
 * A button that offers several ways of one action (an export in one of the formats). The menu is a popover in the top
 * layer beside the button. Keyboard: Enter, Space or an arrow opens it, the arrows, Home and End move, Escape closes it and
 * gives the focus back to the button.
 * @param props The props.
 * @returns The button with its menu.
 */
export function MenuButton<T extends string>({
    label,
    icon,
    menuLabel,
    actions,
    busy = false,
    disabled = false,
    onChoose,
}: MenuButtonProps<T>) {
    const id = useId();
    const button = useRef<HTMLButtonElement | null>(null);
    const panel = useRef<HTMLDivElement>(null);
    const [open, setOpen] = useState(false);

    // Shows the menu next to the button, below when it fits there, and gives it the focus.
    useEffect(() => {
        const menu = panel.current;
        const anchor = button.current;
        if (!open || !menu || !anchor) {
            return;
        }

        menu.showPopover();
        const place = () => {
            const rect = anchor.getBoundingClientRect();
            const width = pageWidth();
            const height = document.documentElement.clientHeight;
            const below = height - rect.bottom - gap - windowMargin;
            const above = rect.top - gap - windowMargin;
            menu.style.setProperty("--_window", `${width}px`);
            const placeBelow = menu.offsetHeight <= below || below >= above;
            menu.style.setProperty("--_room", `${Math.max(placeBelow ? below : above, 0)}px`);
            menu.style.top = placeBelow ? `${rect.bottom + gap}px` : "auto";
            menu.style.bottom = placeBelow ? "auto" : `${height - rect.top + gap}px`;
            menu.style.left = `${Math.max(windowMargin, Math.min(rect.left, width - menu.offsetWidth - windowMargin))}px`;
        };

        place();
        itemsOf(menu)[0]?.focus({ preventScroll: true });

        // A pointer outside, a scroll of the page or a resize closes the menu.
        const outside = (event: PointerEvent) => {
            if (!menu.contains(event.target as Node) && !anchor.contains(event.target as Node)) {
                setOpen(false);
            }
        };
        const scroll = (event: Event) => {
            if (!menu.contains(event.target as Node)) {
                setOpen(false);
            }
        };
        const resize = () => setOpen(false);
        document.addEventListener("pointerdown", outside, true);
        document.addEventListener("scroll", scroll, true);
        window.addEventListener("resize", resize);
        return () => {
            document.removeEventListener("pointerdown", outside, true);
            document.removeEventListener("scroll", scroll, true);
            window.removeEventListener("resize", resize);
            if (menu.matches(":popover-open")) {
                menu.hidePopover();
            }
        };
    }, [open]);

    /**
     * Closes the menu and gives the focus back to the button.
     */
    function close(): void {
        button.current?.focus({ preventScroll: true });
        setOpen(false);
    }

    /**
     * Moves the focus through the actions, round and round.
     * @param event The key event.
     */
    function keyDown(event: KeyboardEvent<HTMLDivElement>): void {
        const items = itemsOf(event.currentTarget);
        const current = items.indexOf(document.activeElement as HTMLElement);
        const steps: Readonly<Record<string, number>> = {
            ArrowDown: (current + 1) % items.length,
            ArrowUp: (current - 1 + items.length) % items.length,
            Home: 0,
            End: items.length - 1,
        };
        const next = steps[event.key];
        if (next !== undefined) {
            event.preventDefault();
            items[next]?.focus();
        } else if (event.key === "Escape") {
            // A dialog around the button stays open.
            event.preventDefault();
            event.stopPropagation();
            close();
        } else if (event.key === "Tab") {
            close();
        }
    }

    /**
     * Closes the menu once the focus left it for something else than its button.
     * @param event The blur of an action.
     */
    function blurred(event: FocusEvent<HTMLDivElement>): void {
        const next = event.relatedTarget;
        if (next && !event.currentTarget.contains(next) && next !== button.current) {
            setOpen(false);
        }
    }

    return (
        <>
            <Button
                variant="secondary"
                icon={icon}
                iconEnd={ChevronDown}
                busy={busy}
                disabled={disabled}
                aria-haspopup="menu"
                aria-expanded={open}
                aria-controls={open ? id : undefined}
                className={styles.button}
                onClick={(event) => {
                    button.current = event.currentTarget;
                    setOpen(!open);
                }}
                onKeyDown={(event) => {
                    if (!open && !busy && (event.key === "ArrowDown" || event.key === "ArrowUp")) {
                        event.preventDefault();
                        button.current = event.currentTarget;
                        setOpen(true);
                    }
                }}
            >
                {label}
            </Button>
            <div
                ref={panel}
                id={id}
                className={styles.menu}
                popover="manual"
                role="menu"
                tabIndex={-1}
                aria-label={menuLabel}
                hidden={!open}
                onKeyDown={keyDown}
                onBlur={blurred}
            >
                {open &&
                    actions.map((action) => (
                        <button
                            key={action.value}
                            type="button"
                            role="menuitem"
                            tabIndex={-1}
                            className={styles.item}
                            onClick={() => {
                                close();
                                onChoose(action.value);
                            }}
                        >
                            <Icon icon={action.icon} />
                            <span className={styles.text}>
                                <span className={styles.name}>{action.label}</span>
                                {action.hint && <span className={styles.hint}>{action.hint}</span>}
                            </span>
                        </button>
                    ))}
            </div>
        </>
    );
}

/**
 * The actions of an open menu.
 * @param menu The menu.
 * @returns Their buttons in order.
 */
function itemsOf(menu: HTMLElement): HTMLElement[] {
    return [...menu.querySelectorAll<HTMLElement>("[role='menuitem']")];
}
