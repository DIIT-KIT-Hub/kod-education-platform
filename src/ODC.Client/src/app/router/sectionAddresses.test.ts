import type { RouteObject } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import { sectionOf, showSectionsOnly } from "./sectionAddresses";

/** A route table shaped like the application's: layout routes without a path, static and dynamic children. */
const routes: RouteObject[] = [
    {
        children: [
            {
                path: "documents",
                children: [{ index: true }, { path: "new" }, { path: ":id" }, { path: ":id/edit" }],
            },
            { path: "chats", children: [{ path: ":chatId?" }] },
            {
                path: "admin",
                children: [{ path: "users" }, { path: "users/new" }, { path: "users/:id" }, { path: "organizations/:code" }],
            },
            { path: "help", children: [{ index: true }, { path: ":topicId" }] },
        ],
    },
];

describe("sectionOf", () => {
    it("cuts an address at its first parameter", () => {
        expect(sectionOf(routes, "", "/documents/42")).toBe("/documents");
        expect(sectionOf(routes, "", "/documents/42/edit")).toBe("/documents");
        expect(sectionOf(routes, "", "/admin/users/42")).toBe("/admin/users");
        expect(sectionOf(routes, "", "/admin/organizations/FUND")).toBe("/admin/organizations");
        expect(sectionOf(routes, "", "/help/documents-card")).toBe("/help");
        expect(sectionOf(routes, "", "/chats/9")).toBe("/chats");
    });

    it("leaves a section and an unknown address alone", () => {
        expect(sectionOf(routes, "", "/documents")).toBeNull();
        expect(sectionOf(routes, "", "/documents/new")).toBeNull();
        expect(sectionOf(routes, "", "/admin/users/new")).toBeNull();
        expect(sectionOf(routes, "", "/chats")).toBeNull();
        expect(sectionOf(routes, "", "/nowhere/1")).toBeNull();
    });

    it("keeps the organization's base", () => {
        expect(sectionOf(routes, "/o/fund", "/o/fund/documents/42")).toBe("/o/fund/documents");
        expect(sectionOf(routes, "/o/fund", "/o/fund/documents")).toBeNull();
    });
});

describe("showSectionsOnly", () => {
    const pushState = window.history.pushState;
    const replaceState = window.history.replaceState;

    afterEach(() => {
        window.history.pushState = pushState;
        window.history.replaceState = replaceState;
        window.history.replaceState(null, "", "/");
    });

    it("writes the section into the address bar and the real place into the entry", () => {
        window.history.replaceState(null, "", "/");
        showSectionsOnly(routes, "");

        window.history.pushState({ usr: { view: "page=2" }, key: "a", idx: 1 }, "", "/documents/42?x=1#top");

        expect(window.location.pathname).toBe("/documents");
        expect(window.location.hash).toBe("#top");
        expect(window.history.state).toEqual({
            usr: { view: "page=2" },
            key: "a",
            idx: 1,
            masked: { pathname: "/documents/42", search: "?x=1", hash: "#top" },
        });

        // A new state of the same entry keeps its real place.
        window.history.replaceState({ usr: null, key: "b", idx: 1 }, "");
        expect(window.history.state.masked.pathname).toBe("/documents/42");

        // A section is written as it is.
        window.history.pushState({ usr: null, key: "c", idx: 2 }, "", "/documents");
        expect(window.location.pathname).toBe("/documents");
        expect(window.history.state.masked).toBeUndefined();
    });

    it("keeps the real place on a reload and drops it when the section itself is opened", () => {
        const kind = vi.spyOn(performance, "getEntriesByType");
        try {
            kind.mockReturnValue([{ type: "reload" } as PerformanceNavigationTiming]);
            window.history.replaceState(
                { usr: null, key: "a", idx: 1, masked: { pathname: "/documents/42", search: "", hash: "" } },
                "",
                "/documents",
            );
            showSectionsOnly(routes, "");
            expect(window.history.state.masked.pathname).toBe("/documents/42");

            kind.mockReturnValue([{ type: "navigate" } as PerformanceNavigationTiming]);
            showSectionsOnly(routes, "");
            expect(window.history.state).toEqual({ usr: null, key: "a", idx: 1 });
            expect(window.location.pathname).toBe("/documents");
        } finally {
            kind.mockRestore();
        }
    });

    it("masks the address the page was opened at", () => {
        window.history.replaceState(null, "", "/admin/users/7");
        showSectionsOnly(routes, "");

        expect(window.location.pathname).toBe("/admin/users");
        expect(window.history.state.masked.pathname).toBe("/admin/users/7");
    });
});
