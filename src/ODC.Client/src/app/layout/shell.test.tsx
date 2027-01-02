import { i18n } from "@lingui/core";
import { act, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { emitLive } from "@/shared/realtime/fakeLive";
import { lastPage } from "@/shared/lib/lastPage";
import { authContextQuery, Permissions } from "@/shared/session/session";
import { makeAuthContext, makeUser } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { json, mockApi, problem } from "@/test/server";
import { AppShell } from "./AppShell";
import styles from "./AppShell.module.css";
import { isCurrent, navigationFor } from "./navigation";
import { UserMenu } from "./UserMenu";

vi.mock("@/shared/realtime/live", () => import("@/shared/realtime/fakeLive"));

/**
 * The addresses of the menu items a user sees.
 * @param permissions The user's permissions.
 * @returns The addresses.
 */
function menuOf(...permissions: string[]): string[] {
    return navigationFor(makeUser({ permissions })).items.map((item) => item.to);
}

describe("navigationFor", () => {
    it("gives everyone the home page, the news, requests and the manual, and leaves the profile to the user's card", () => {
        expect(menuOf()).toEqual(["/", "/news", "/requests", "/help"]);
    });

    it("adds the sections the user's permissions open", () => {
        expect(menuOf(Permissions.documentsView, Permissions.chatsUse, Permissions.structureView)).toEqual([
            "/",
            "/documents",
            "/documents/resolutions",
            "/contracts",
            "/chats",
            "/news",
            "/requests",
            "/structure",
            "/exchange",
            "/help",
        ]);
    });

    it.each([Permissions.usersExport, Permissions.usersImport, Permissions.counterpartiesManage, Permissions.appealsView])(
        "adds the files and imports with %s",
        (permission) => {
            expect(menuOf(Permissions.chatsUse)).not.toContain("/exchange");
            expect(menuOf(permission)).toContain("/exchange");
        },
    );

    it("leaves the files and imports out for a guest of the organization", () => {
        const guest = makeUser({ permissions: [Permissions.documentsView] });

        const addresses = navigationFor(guest, [], true).items.map((item) => item.to);
        expect(addresses).toContain("/documents");
        expect(addresses).not.toContain("/exchange");
    });

    it.each([Permissions.usersView, Permissions.rolesManage, Permissions.auditView, Permissions.ticketsManage, Permissions.newsManage])(
        "opens the administration with %s",
        (permission) => {
            expect(menuOf(permission)).toContain("/admin");
        },
    );

    it.each([Permissions.integrationsUse, Permissions.integrationsManage, Permissions.usersManage])(
        "adds the integrations with %s",
        (permission) => {
            expect(menuOf(permission)).toContain("/integrations");
        },
    );

    it("adds the overview of the documents for whoever manages them", () => {
        expect(menuOf(Permissions.documentsView)).not.toContain("/documents/overview");
        expect(menuOf(Permissions.documentsView, Permissions.documentsManage)).toContain("/documents/overview");
    });

    it("shows the resolutions to whoever sees documents", () => {
        expect(menuOf(Permissions.documentsView)).toContain("/documents/resolutions");
        expect(menuOf(Permissions.documentsView)).not.toContain("/documents/control");
    });

    it.each([Permissions.documentsControl, Permissions.documentsManage])("adds the control of the execution with %s", (permission) => {
        expect(menuOf(permission)).toContain("/documents/control");
    });

    it.each([Permissions.documentsRegister, Permissions.documentsManage])("adds the registration journals with %s", (permission) => {
        expect(menuOf(Permissions.documentsView)).not.toContain("/documents/journals");
        expect(menuOf(Permissions.documentsView, permission)).toContain("/documents/journals");
    });

    it.each([Permissions.documentsCreate, Permissions.counterpartiesManage])("adds the counterparties with %s", (permission) => {
        expect(menuOf(permission)).toContain("/counterparties");
    });

    it.each([Permissions.documentsCaseFiles, Permissions.documentsDestroy])("adds the cases with %s", (permission) => {
        expect(menuOf(Permissions.documentsView)).not.toContain("/case-files");
        expect(menuOf(permission)).toContain("/case-files");
    });

    it.each([Permissions.appealsView, Permissions.appealsManage])("adds the citizens' appeals with %s", (permission) => {
        expect(menuOf(Permissions.documentsView)).not.toContain("/appeals");
        expect(menuOf(permission)).toContain("/appeals");
    });

    it("adds the citizens' appeals for whoever carries one out, without a permission", () => {
        const reader = makeUser({ permissions: [Permissions.documentsView] });

        expect(navigationFor(reader, ["appeals"]).items.map((item) => item.to)).toContain("/appeals");
        expect(navigationFor(reader, ["something-else"]).items.map((item) => item.to)).not.toContain("/appeals");
    });

    it("drops a section with no items for the user", () => {
        const groups = navigationFor(makeUser({ permissions: [] })).groups.map((group) => group.id);

        expect(groups).not.toContain("work");
        expect(groups).toContain("personal");
    });

    it.each([
        ["/", "/", true],
        ["/", "/documents", false],
        ["/documents", "/documents", true],
        ["/documents", "/documents/42", true],
        ["/documents", "/documents-old", false],
        ["/news", "/news/manage", true],
    ])("treats %s as current on %s: %s", (to, pathname, expected) => {
        expect(isCurrent(to, pathname)).toBe(expected);
    });

    it("names every item in the current language", () => {
        expect(navigationFor(makeUser()).items.map((item) => i18n._(item.text))).toContain("Документи");
    });
});

describe("AppShell", () => {
    /** The files of the person nobody has seen yet. */
    let files = { exports: 0, imports: 0 };
    /** The deals the person is in. */
    let deals: { id: string }[] = [];
    beforeEach(() => {
        files = { exports: 0, imports: 0 };
        deals = [];
    });

    /**
     * Renders the shell at an address for a user.
     * @param url The address.
     * @param permissions The user's permissions.
     * @returns The rendered page.
     */
    function renderShell(url: string, permissions?: string[]) {
        mockApi("get", "/api/v1/jobs/unseen", () => json(files));
        mockApi("get", "/api/v1/notifications/unread-count", { count: 2 });
        mockApi("get", "/api/v1/deal-rooms/everywhere", () => json(deals));
        mockApi("get", "/api/v1/chats", [
            {
                id: "c",
                kind: "Direct",
                title: null,
                members: [],
                memberCount: 2,
                lastMessage: null,
                lastActivityAt: "2026-11-08T08:00:00Z",
                lastSequence: 3,
                lastReadSequence: 0,
                unreadCount: 3,
            },
        ]);
        return renderPage(<AppShell />, { path: "*", url, user: permissions ? makeUser({ permissions }) : makeUser() });
    }

    it("leads to the deals whoever is in one, without any permission", async () => {
        deals = [{ id: "deal-1" }];
        renderShell("/", []);

        const menu = within(await screen.findByRole("complementary", { name: "Головне меню" }));
        expect(await menu.findByRole("link", { name: /Угоди/ })).toHaveAttribute("href", "/deals");
    });

    it("shows only the menu items the user may open", async () => {
        renderShell("/", []);

        const menu = await screen.findByRole("complementary", { name: "Головне меню" });
        expect(within(menu).getByRole("link", { name: /Новини/ })).toBeInTheDocument();
        expect(within(menu).queryByRole("link", { name: /Документи/ })).not.toBeInTheDocument();
        expect(within(menu).queryByRole("link", { name: /Адміністрування/ })).not.toBeInTheDocument();
    });

    it("leads phones and tablets to the same menu through the burger, with no bar at the bottom", async () => {
        renderShell("/", [Permissions.documentsView, Permissions.chatsUse]);
        await screen.findByRole("complementary", { name: "Головне меню" });

        const burger = screen.getByRole("button", { name: "Меню" });
        expect(burger).toHaveAttribute("popovertarget", "app-drawer");
        const drawer = document.getElementById("app-drawer");
        expect(drawer).toHaveAttribute("popover", "auto");
        // The drawer holds the whole menu, the user's card included; nothing else names a part of it.
        const menu = within(drawer as HTMLElement);
        expect(menu.getByRole("link", { name: "Головна", hidden: true })).toHaveAttribute("href", "/");
        expect(menu.getByRole("link", { name: /Документи/, hidden: true })).toHaveAttribute("href", "/documents");
        expect(menu.getByRole("link", { name: /Мій профіль/, hidden: true })).toHaveAttribute("href", "/profile");
        expect(screen.queryByRole("navigation", { name: "Швидка навігація", hidden: true })).not.toBeInTheDocument();
        // Unread chats, which the folded menu hides, mark the burger.
        await waitFor(() => expect(burger.parentElement).toHaveAttribute("data-unread"));
    });

    it("counts the files that are ready beside their page as soon as one is, and marks the burger", async () => {
        renderShell("/", [Permissions.documentsView]);
        const menu = within(await screen.findByRole("complementary", { name: "Головне меню" }));
        const burger = screen.getByRole("button", { name: "Меню" });
        const link = menu.getByRole("link", { name: /Файли та імпорт/ });
        expect(within(link).queryByLabelText(/Нових/u)).not.toBeInTheDocument();
        expect(burger.parentElement).not.toHaveAttribute("data-unread");

        files = { exports: 1, imports: 0 };
        emitLive("JobChanged", "job-1");

        expect(await within(link).findByLabelText("Нових: 1")).toHaveTextContent("1");
        expect(burger.parentElement).toHaveAttribute("data-unread");
    });

    it("shows the citizens' appeals as soon as the person gets one to carry out", async () => {
        const { queryClient } = renderShell("/appeals", [Permissions.documentsView]);
        const menu = await screen.findByRole("complementary", { name: "Головне меню" });
        expect(within(menu).queryByRole("link", { name: /Звернення громадян/ })).not.toBeInTheDocument();

        act(() => {
            queryClient.setQueryData(authContextQuery.queryKey, (context) => context && { ...context, duties: ["appeals"] });
        });

        expect(await within(menu).findByRole("link", { name: /Звернення громадян/ })).toHaveAttribute("href", "/appeals");
    });

    it("marks the overview of the documents alone, not the register above it", async () => {
        renderShell("/documents/overview", [Permissions.documentsView, Permissions.documentsManage]);

        const menu = await screen.findByRole("complementary", { name: "Головне меню" });
        expect(within(menu).getByRole("link", { name: "Огляд" })).toHaveAttribute("aria-current", "page");
        expect(within(menu).getByRole("link", { name: "Документи" })).not.toHaveAttribute("aria-current");
    });

    it("remembers the page the user is on, for the manual's way back", async () => {
        renderShell("/documents?x=1#route");

        await screen.findByRole("complementary", { name: "Головне меню" });
        await waitFor(() => expect(lastPage().path).toBe("/documents?x=1#route"));
    });

    it("marks the bell on the page of the notifications and the user's card on the profile", async () => {
        const { router } = renderShell("/notifications");
        const menu = await screen.findByRole("complementary", { name: "Головне меню" });

        expect(within(menu).getByRole("button", { name: /Сповіщення/ })).toHaveClass(String(styles.active));
        await act(() => router.navigate("/profile/security"));
        expect(within(menu).getByRole("button", { name: /Сповіщення/ })).not.toHaveClass(String(styles.active));
        expect(within(menu).getByRole("link", { name: /Мій профіль/ })).toHaveAttribute("aria-current", "page");
    });

    it("offers a link that skips to the content and keeps the view of the page", async () => {
        const { user, router } = renderShell("/");

        await user.click(await screen.findByRole("link", { name: "Перейти до змісту" }));

        expect(document.getElementById("main")).toHaveFocus();
        expect(router.state.location.hash).toBe("");
    });

    it("takes the focus to the content of a new page, not of a new view of the same page", async () => {
        const { user, router } = renderShell("/", []);
        const main = document.getElementById("main");

        const menu = await screen.findByRole("complementary", { name: "Головне меню" });
        await user.click(within(menu).getByRole("link", { name: /Новини/ }));
        await waitFor(() => expect(main).toHaveFocus());

        const field = document.createElement("input");
        main?.append(field);
        field.focus();
        await router.navigate("/news", { state: { view: "page=2" } });
        expect(field).toHaveFocus();
    });

    it("collapses the desktop sidebar to a rail and back, naming its sections and entries beside the icons", async () => {
        const root = document.documentElement;
        root.setAttribute("data-sidebar", "expanded");
        vi.spyOn(window, "matchMedia").mockImplementation((query: string) => ({ matches: true, media: query }) as MediaQueryList);
        try {
            const { user } = renderShell("/", []);
            const menu = screen.getByRole("complementary", { name: "Головне меню" });
            const home = within(menu).getByRole("link", { name: "Головна" });
            const section = within(menu).getByRole("button", { name: "Спілкування" });

            // The expanded menu shows the names itself.
            await user.hover(home);
            const names = screen.getAllByText("Головна").length;

            await user.click(await screen.findByRole("button", { name: "Згорнути меню" }));
            expect(root).toHaveAttribute("data-sidebar", "collapsed");
            await user.hover(home);
            // The name stands beside the icon in a tooltip of its own (hidden from screen readers: the link has it).
            await waitFor(() => expect(screen.getAllByText("Головна")).toHaveLength(names + 1));

            // The rail is the same accordion: the icon of a section opens its entries (the home page opened this one itself).
            await user.click(section);
            expect(section).toHaveAttribute("aria-expanded", "false");
            await user.click(section);
            expect(section).toHaveAttribute("aria-expanded", "true");
            expect(
                within(menu)
                    .getByRole("link", { name: /Новини/ })
                    .closest("[inert]"),
            ).toBeNull();

            // A click in the middle of a move turns it around: no state refuses it.
            await user.click(screen.getByRole("button", { name: "Розгорнути меню" }));
            expect(root).toHaveAttribute("data-sidebar", "expanded");
            await user.click(screen.getByRole("button", { name: "Згорнути меню" }));
            expect(root).toHaveAttribute("data-sidebar", "collapsed");
        } finally {
            vi.restoreAllMocks();
            root.removeAttribute("data-sidebar");
        }
    });
});

describe("UserMenu", () => {
    it("links to the profile and signs out after confirmation", async () => {
        const logout = mockApi("post", "/api/v1/auth/logout", 204);
        mockApi("get", "/api/v1/auth/context", makeAuthContext(null));
        const { user, queryClient } = renderPage(<UserMenu />, { path: "/" });
        queryClient.setQueryData(["chats", "list"], []);

        expect(screen.getByRole("link", { name: /Мій профіль/ })).toHaveAttribute("href", "/profile");
        await user.click(screen.getByRole("button", { name: "Вийти" }));
        const dialog = within((await screen.findByRole("heading", { name: "Вийти з кабінету?" })).closest("dialog") as HTMLElement);
        await user.click(dialog.getAllByRole("button", { name: "Вийти" }).at(-1) as HTMLElement);

        expect(await navigatedTo()).toBe("/account/login");
        expect(logout[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
        // Nothing of the signed-out person stays for the next one in this tab.
        expect(queryClient.getQueryData(["chats", "list"])).toBeUndefined();
    });

    it("tells that the profile was chosen, so the drawer closes", async () => {
        const onNavigate = vi.fn();
        const { user } = renderPage(<UserMenu onNavigate={onNavigate} />, { path: "/" });

        await user.click(screen.getByRole("link", { name: /Мій профіль/ }));

        expect(onNavigate).toHaveBeenCalledTimes(1);
        expect(await navigatedTo()).toBe("/profile");
    });

    it("stays signed in when the question is cancelled", async () => {
        const logout = mockApi("post", "/api/v1/auth/logout", 204);
        const { user } = renderPage(<UserMenu />, { path: "/" });

        await user.click(screen.getByRole("button", { name: "Вийти" }));
        const dialog = within((await screen.findByRole("heading", { name: "Вийти з кабінету?" })).closest("dialog") as HTMLElement);
        await user.click(dialog.getByRole("button", { name: "Скасувати" }));

        expect(logout).toHaveLength(0);
    });

    it("forgets the person even when the server does not answer, and leads to the page that repeats the sign-out", async () => {
        mockApi("post", "/api/v1/auth/logout", () => problem(500, "error", "Сервер недоступний."));
        const { user, queryClient, router } = renderPage(<UserMenu />, { path: "/" });
        queryClient.setQueryData(["chats", "list"], []);

        await user.click(screen.getByRole("button", { name: "Вийти" }));
        const dialog = within((await screen.findByRole("heading", { name: "Вийти з кабінету?" })).closest("dialog") as HTMLElement);
        await user.click(dialog.getAllByRole("button", { name: "Вийти" }).at(-1) as HTMLElement);

        expect(await navigatedTo()).toBe("/account/sign-out");
        expect(router.state.location.state).toEqual({ signOut: "unfinished", userId: makeUser().id });
        expect(queryClient.getQueryData(["chats", "list"])).toBeUndefined();
        expect(queryClient.getQueryData(authContextQuery.queryKey)).toMatchObject({ user: null, organizations: [] });
    });
});
