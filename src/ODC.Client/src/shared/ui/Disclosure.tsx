import type { LucideIcon } from "lucide-react";
import { useEffect, useRef, type ReactNode } from "react";
import unfold from "@/shared/styles/unfold.module.css";
import styles from "./Disclosure.module.css";
import { Icon } from "./Icon";

/**
 * Props of {@link Disclosure}.
 */
export interface DisclosureProps {
    /** The row that is always shown: a question or the name of what is inside. */
    readonly title: ReactNode;
    /** A muted line under the title: when one needs what is inside. */
    readonly hint?: ReactNode;
    /** An icon in front of the title. */
    readonly icon?: LucideIcon;
    /** A number beside the knob (how many items are inside). */
    readonly count?: number;
    /** Unfolds the panel when it becomes true (something inside needs attention); the person may fold it again. */
    readonly open?: boolean;
    /** What unfolds. */
    readonly children: ReactNode;
}

/**
 * A folding panel in the design system style: a sheet that unfolds under a perforated line. It is the native `details`
 * element, so the keyboard, screen readers and the browser's search in the page work by themselves, and it needs no
 * JavaScript; the look and the motion are CSS only.
 * @param props The props.
 * @returns The panel.
 */
export function Disclosure({ title, hint, icon, count, open = false, children }: DisclosureProps) {
    const panel = useRef<HTMLDetailsElement>(null);

    useEffect(() => {
        if (open && panel.current) {
            panel.current.open = true;
        }
    }, [open]);

    return (
        <details ref={panel} className={`${unfold.unfold} ${styles.disclosure}`}>
            <summary className={styles.summary}>
                {icon && (
                    <span className={styles.tile}>
                        <Icon icon={icon} />
                    </span>
                )}
                <span className={styles.text}>
                    <span className={styles.title}>{title}</span>
                    {hint && <span className={styles.hint}>{hint}</span>}
                </span>
                {count !== undefined && <span className={styles.meta}>{count}</span>}
                <span className={styles.knob} aria-hidden="true">
                    <span className={styles.bar} />
                    <span className={styles.bar} />
                </span>
            </summary>
            <div className={styles.fold}>
                <div className={styles.sheet}>{children}</div>
            </div>
        </details>
    );
}
