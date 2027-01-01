import { useSyncExternalStore } from "react";
import { applyColors } from "./interfaceColors";
import { currentTheme, rememberTheme, writePreference, type Theme } from "./theme";

/**
 * Subscribes to changes of the <html> preference attributes (data-theme, data-sidebar).
 * @param onChange Called after a change.
 * @returns The unsubscribe function.
 */
function subscribe(onChange: () => void): () => void {
    const observer = new MutationObserver(onChange);
    observer.observe(document.documentElement, { attributes: true, attributeFilter: ["data-theme", "data-sidebar"] });
    return () => observer.disconnect();
}

/**
 * Gets whether the desktop sidebar is collapsed to an icon rail.
 * @returns True when collapsed.
 */
function sidebarCollapsed(): boolean {
    return document.documentElement.getAttribute("data-sidebar") === "collapsed";
}

/**
 * Changes the theme, with the colours the person chose for it, and remembers the choice.
 * @param theme The theme.
 */
export function setTheme(theme: Theme): void {
    document.documentElement.setAttribute("data-theme", theme);
    applyColors();
    rememberTheme(theme);
}

/** How long the sidebar counts as moving, in milliseconds: longer than its move (--_sidebar-move). */
const sidebarMove = 400;

/** The end of the move under way. */
let sidebarStop: ReturnType<typeof setTimeout> | undefined;

/**
 * Collapses or expands the desktop sidebar and remembers the choice. It slides only for this: when the window changes its
 * size, the text and the widths of the menu change together, and a panel that slid after its content cut the last button of
 * the menu meanwhile (review R16-06).
 */
export function toggleSidebar(): void {
    const collapsed = !sidebarCollapsed();
    clearTimeout(sidebarStop);
    document.documentElement.setAttribute("data-sidebar-moves", "");
    sidebarStop = setTimeout(() => document.documentElement.removeAttribute("data-sidebar-moves"), sidebarMove);
    document.documentElement.setAttribute("data-sidebar", collapsed ? "collapsed" : "expanded");
    writePreference("odc-sidebar", collapsed ? "collapsed" : "expanded");
}

/**
 * Reads the current theme and re-renders when it changes.
 * @returns The theme.
 */
export function useTheme(): Theme {
    return useSyncExternalStore(subscribe, currentTheme);
}

/**
 * Reads whether the desktop sidebar is collapsed and re-renders when it changes.
 * @returns True when collapsed.
 */
export function useSidebarCollapsed(): boolean {
    return useSyncExternalStore(subscribe, sidebarCollapsed);
}

export { readPreference, type Theme } from "./theme";
