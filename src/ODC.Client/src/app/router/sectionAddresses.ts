import { matchRoutes, type RouteObject } from "react-router";

/**
 * A location as React Router's browser history keeps it in `history.state`.
 */
interface Place {
    /** The path. */
    readonly pathname: string;
    /** The query string. */
    readonly search: string;
    /** The fragment. */
    readonly hash: string;
}

/**
 * The state React Router keeps in a history entry: `masked` is the real location while the address bar shows another
 * (React Router reads it back on a reload and on back / forward).
 */
interface EntryState {
    /** The application's own state of the entry. */
    readonly usr?: unknown;
    /** The entry's key. */
    readonly key?: string;
    /** The entry's index. */
    readonly idx?: number;
    /** The real location of the entry when the address bar shows only its section. */
    readonly masked?: Place;
}

/**
 * Reads a value of `history.state` as React Router's entry state.
 * @param value The value.
 * @returns The state, or null when it is not an object.
 */
function entryOf(value: unknown): EntryState | null {
    return typeof value === "object" && value !== null ? value : null;
}

/**
 * How the page was opened: `navigate` (a link, the address bar), `reload` or `back_forward`.
 * @returns The navigation type, or undefined where the browser does not tell.
 */
function navigationType(): string | undefined {
    const entries = typeof performance.getEntriesByType === "function" ? performance.getEntriesByType("navigation") : [];
    const [entry] = entries as PerformanceNavigationTiming[];
    return entry?.type;
}

/**
 * The section of an address: the path up to its first route parameter (`/documents/42/edit` → `/documents`,
 * `/admin/users/42` → `/admin/users`). An address without parameters is a section of its own.
 * @param routes The route table.
 * @param basename The base of the addresses (the organization's `/o/{code}`, or empty).
 * @param pathname The path, with the base.
 * @returns The section's path with the base, or null when the path is a section already or matches no route.
 */
export function sectionOf(routes: RouteObject[], basename: string, pathname: string): string | null {
    const matches = matchRoutes(routes, pathname, basename || "/");
    if (!matches) {
        return null;
    }

    let parent = "/";
    for (const match of matches) {
        const path = match.route.path;
        if (path && /[:*]/.test(path)) {
            const fixed = path.split("/").filter(Boolean);
            const prefix = fixed.slice(
                0,
                fixed.findIndex((segment) => /^[:*]/.test(segment)),
            );
            const section = [parent.replace(/\/+$/, ""), ...prefix].join("/") || "/";
            const address = `${basename}${section.startsWith("/") ? section : `/${section}`}`;
            return address === pathname.replace(/\/+$/, "") ? null : address;
        }

        parent = match.pathname;
    }

    return null;
}

/**
 * Shows only the section in the address bar (the product's rule: no identifiers in addresses), while the router keeps
 * working on the real address: every history entry the router writes for a deeper address gets the section as its URL
 * and the real location in `masked`, which React Router reads back on a reload and on back / forward. The address the
 * page was opened at (a link from an e-mail) is masked the same way at once. A fragment navigation (a skip link, the
 * manual's "On this page") keeps the real location of the entry it left.
 * @param routes The route table.
 * @param basename The base of the addresses (the organization's `/o/{code}`, or empty).
 */
export function showSectionsOnly(routes: RouteObject[], basename: string): void {
    const history = window.history;
    const push = history.pushState.bind(history);
    const replace = history.replaceState.bind(history);
    let current = entryOf(history.state);

    /**
     * Turns the state and address of a new entry into the masked ones.
     * @param state The state the router writes.
     * @param url The address it writes, or nothing to keep the current one.
     * @returns The state and address to write.
     */
    function mask(state: unknown, url: string | URL | null | undefined): [unknown, string | URL | null | undefined] {
        const entry = entryOf(state);
        if (!entry || entry.masked) {
            return [state, url];
        }

        if (url == null) {
            // The same address with a new state (the router's index, a list's view): it keeps its real location.
            const masked = entryOf(history.state)?.masked;
            return [masked ? { ...entry, masked } : state, url];
        }

        const target = new URL(url, window.location.href);
        if (target.origin !== window.location.origin) {
            return [state, url];
        }

        const section = sectionOf(routes, basename, target.pathname);
        if (!section) {
            return [state, url];
        }

        return [{ ...entry, masked: { pathname: target.pathname, search: target.search, hash: target.hash } }, `${section}${target.hash}`];
    }

    history.pushState = (state: unknown, unused: string, url?: string | URL | null) => {
        const [next, address] = mask(state, url);
        push(next, unused, address);
        current = entryOf(history.state);
    };
    history.replaceState = (state: unknown, unused: string, url?: string | URL | null) => {
        const [next, address] = mask(state, url);
        replace(next, unused, address);
        current = entryOf(history.state);
    };

    // Registered before the router's own listener, so the router reads the repaired entry.
    window.addEventListener("popstate", () => {
        const left = current;
        if (history.state === null && left?.masked) {
            // A fragment link from a masked entry: the new entry is the same place with another fragment.
            replace(
                {
                    ...left,
                    key: Math.random().toString(36).slice(2, 10),
                    idx: (left.idx ?? 0) + 1,
                    masked: { ...left.masked, hash: window.location.hash },
                },
                "",
                window.location.href,
            );
        }

        current = entryOf(history.state);
    });

    // The address the page was opened at. A new navigation to the address the entry shows (the section typed into the
    // address bar while a card is open) keeps the entry's state in Chromium: it means the section, not the card the
    // state remembers. Only a reload and back / forward go back to the real location.
    let opened = entryOf(history.state) ?? { usr: null, key: "default" };
    if (opened.masked && navigationType() === "navigate") {
        opened = { usr: opened.usr, key: opened.key, idx: opened.idx };
        replace(opened, "", window.location.href);
        current = opened;
    }

    if (!opened.masked) {
        const [state, address] = mask(opened, window.location.href);
        if (address !== window.location.href) {
            replace(state, "", address);
            current = entryOf(history.state);
        }
    }
}
