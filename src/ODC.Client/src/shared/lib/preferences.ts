import { useSyncExternalStore } from "react";
import { applyColors } from "./interfaceColors";
import { currentTheme, writePreference, type Theme } from "./theme";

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
    writePreference("odc-theme", theme);
}

/**
 * Collapses or expands the desktop sidebar and remembers the choice.
 */
export function toggleSidebar(): void {
    const collapsed = !sidebarCollapsed();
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
