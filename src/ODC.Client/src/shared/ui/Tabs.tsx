import type { LucideIcon } from "lucide-react";
import { useEffect, useRef, type ReactNode } from "react";
import { Link } from "react-router";
import { viewTarget } from "@/shared/lib/viewParams";
import { Icon } from "./Icon";
import styles from "./Tabs.module.css";

/**
 * Props of {@link Tabs}.
 */
export interface TabsProps {
    /** The accessible name of the navigation. */
    readonly label: string;
    /** The tabs ({@link Tab}). */
    readonly children: ReactNode;
}

/**
 * A row of pill-shaped tabs that link to sections (each tab is an address, so the browser history works). Where the row
 * is wider than the screen it scrolls sideways, and the current tab is brought into sight: a page opened on its last
 * section would otherwise show no current tab at all.
 * @param props The props.
 * @returns The tabs.
 */
export function Tabs({ label, children }: TabsProps) {
    const row = useRef<HTMLElement>(null);
    const shown = useRef<Element | null>(null);

    useEffect(() => {
        const current = row.current?.querySelector<HTMLElement>("[aria-current='page']");
        if (row.current && current && current !== shown.current) {
            row.current.scrollLeft = current.offsetLeft - (row.current.clientWidth - current.offsetWidth) / 2;
            shown.current = current;
        }
    });

    return (
        <nav ref={row} className={styles.tabs} aria-label={label}>
            {children}
        </nav>
    );
}

/**
 * Props of {@link Tab}.
 */
export interface TabProps {
    /** The application route; a query string is the view of the page (kept out of the address bar). */
    readonly to: string;
    /** Whether this tab is the current section. */
    readonly active: boolean;
    /** An icon before the label. */
    readonly icon?: LucideIcon;
    /** The label. */
    readonly children: ReactNode;
}

/**
 * A tab of {@link Tabs}.
 * @param props The props.
 * @returns The tab.
 */
export function Tab({ to, active, icon, children }: TabProps) {
    return (
        <Link {...viewTarget(to)} className={styles.tab} aria-current={active ? "page" : undefined}>
            {icon && <Icon icon={icon} />}
            {children}
        </Link>
    );
}
