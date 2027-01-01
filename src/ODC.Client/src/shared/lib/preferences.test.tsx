import { act, render, screen, waitFor } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { readPreference, setTheme, toggleSidebar, useSidebarCollapsed, useTheme } from "./preferences";
import { restoreTheme } from "./theme";

/**
 * Shows the current preferences.
 * @returns The values.
 */
function Probe() {
    const theme = useTheme();
    const collapsed = useSidebarCollapsed();
    return (
        <p>
            {theme} {collapsed ? "collapsed" : "expanded"}
        </p>
    );
}

beforeEach(() => {
    window.localStorage.clear();
});

afterEach(() => {
    document.documentElement.removeAttribute("data-theme");
    document.documentElement.removeAttribute("data-sidebar");
    vi.useRealTimers();
    vi.restoreAllMocks();
});

describe("toggleSidebar", () => {
    it("lets the menu slide only while it is folded or unfolded (R16-06)", () => {
        vi.useFakeTimers();
        const root = document.documentElement;
        expect(root).not.toHaveAttribute("data-sidebar-moves");

        toggleSidebar();
        vi.advanceTimersByTime(300);
        toggleSidebar();
        vi.advanceTimersByTime(300);
        expect(root).toHaveAttribute("data-sidebar-moves");

        vi.advanceTimersByTime(100);
        expect(root).not.toHaveAttribute("data-sidebar-moves");
        expect(root).toHaveAttribute("data-sidebar", "expanded");
    });
});

describe("setTheme", () => {
    it("changes the theme and remembers the choice", () => {
        setTheme("dark");
        expect(document.documentElement).toHaveAttribute("data-theme", "dark");
        expect(window.localStorage.getItem("odc-theme")).toBe("dark");

        setTheme("light");
        expect(document.documentElement).toHaveAttribute("data-theme", "light");
        expect(window.localStorage.getItem("odc-theme")).toBe("light");
    });

    it("treats an unknown theme as light", () => {
        document.documentElement.setAttribute("data-theme", "sepia");
        render(<Probe />);
        expect(screen.getByText("light expanded")).toBeInTheDocument();
    });

    it("still switches when the storage is blocked", () => {
        vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => {
            throw new Error("blocked");
        });
        expect(() => setTheme("dark")).not.toThrow();
        expect(document.documentElement).toHaveAttribute("data-theme", "dark");
    });
});

describe("restoreTheme", () => {
    it("writes the chosen theme back into an emptied storage and leaves a stored one", () => {
        setTheme("dark");
        window.localStorage.clear();
        restoreTheme();
        expect(window.localStorage.getItem("odc-theme")).toBe("dark");

        window.localStorage.setItem("odc-theme", "light");
        restoreTheme();
        expect(window.localStorage.getItem("odc-theme")).toBe("light");
    });

    it("takes the choice of another tab", () => {
        setTheme("dark");
        window.dispatchEvent(new StorageEvent("storage", { key: "odc-theme", newValue: "light" }));
        window.localStorage.clear();
        // The emptied storage tells of no choice.
        window.dispatchEvent(new StorageEvent("storage", { key: null, newValue: null }));
        restoreTheme();
        expect(window.localStorage.getItem("odc-theme")).toBe("light");
    });
});

describe("toggleSidebar", () => {
    it("collapses and expands the sidebar, remembering the choice", () => {
        toggleSidebar();
        expect(document.documentElement).toHaveAttribute("data-sidebar", "collapsed");
        expect(window.localStorage.getItem("odc-sidebar")).toBe("collapsed");

        toggleSidebar();
        expect(document.documentElement).toHaveAttribute("data-sidebar", "expanded");
        expect(window.localStorage.getItem("odc-sidebar")).toBe("expanded");
    });
});

describe("readPreference", () => {
    it("reads a stored value", () => {
        window.localStorage.setItem("odc-theme", "dark");
        expect(readPreference("odc-theme")).toBe("dark");
        expect(readPreference("missing")).toBeNull();
    });

    it("returns null when the storage is blocked", () => {
        vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => {
            throw new Error("blocked");
        });
        expect(readPreference("odc-theme")).toBeNull();
    });
});

describe("useTheme and useSidebarCollapsed", () => {
    it("read the attributes of the document and follow their changes", async () => {
        render(<Probe />);
        expect(screen.getByText("light expanded")).toBeInTheDocument();

        act(() => setTheme("dark"));
        await waitFor(() => expect(screen.getByText("dark expanded")).toBeInTheDocument());

        act(() => toggleSidebar());
        await waitFor(() => expect(screen.getByText("dark collapsed")).toBeInTheDocument());
    });
});
