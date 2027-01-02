import { I18nProvider } from "@lingui/react";
import { QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import { RouterProvider, createMemoryRouter, isRouteErrorResponse, matchRoutes, type RouteObject } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import { helpChapters } from "@/features/help/lib/contents";
import { newRecoveryCodesPath } from "@/features/profile/lib/newRecoveryCodes";
import { NewRecoveryCodesPage } from "@/features/profile/pages/NewRecoveryCodesPage";
import { i18n } from "@/shared/i18n/i18n";
import { authContextQuery, Permissions } from "@/shared/session/session";
import { makeAuthContext, makeUser, type Schemas } from "@/test/factories";
import { adminPermissions } from "@/app/layout/navigation";
import { queryClient } from "@/app/providers/queryClient";
import "./router";

/** What the application gave to `createBrowserRouter` (the mock below keeps it; mocks reset between tests). */
const given = vi.hoisted((): { routes: unknown[]; options: unknown } => ({ routes: [], options: undefined }));

// The router is created at module level with the browser's history: capture its route table instead and run the same
// routes in memory routers.
vi.mock("react-router", async (importOriginal) => ({
    ...(await importOriginal<typeof import("react-router")>()),
    createBrowserRouter: (routes: RouteObject[], options: unknown) => {
        given.routes = routes;
        given.options = options;
        return {};
    },
}));

// The shell loads notifications, chats and more: the routes are what is under test, not the menu.
vi.mock("@/app/layout/AppShell", async () => {
    const { Outlet: Inner } = await import("react-router");
    return { AppShell: () => <Inner /> };
});

/**
 * The route table the application gave to `createBrowserRouter`.
 * @returns The routes and the options.
 */
function captured() {
    return { routes: given.routes as RouteObject[], options: given.options };
}

/**
 * Puts the auth context of a user (or a visitor) into the app's query cache.
 * @param user The user, or null for a visitor.
 */
function signedIn(user: Schemas["CurrentUserResponseDto"] | null) {
    queryClient.setQueryData(authContextQuery.queryKey, makeAuthContext(user));
}

const routers: ReturnType<typeof createMemoryRouter>[] = [];

/**
 * Opens an address in a memory router with the application's routes and waits until its loaders and lazy modules settled.
 * @param url The address.
 * @returns The router.
 */
async function open(url: string) {
    const router = createMemoryRouter(captured().routes, { initialEntries: [url] });
    routers.push(router);
    await waitFor(() => expect(router.state.initialized && router.state.navigation.state === "idle").toBe(true));
    return router;
}

/**
 * Where the router ended up.
 * @param router The router.
 * @returns The path with the query string.
 */
function at(router: ReturnType<typeof createMemoryRouter>): string {
    return router.state.location.pathname + router.state.location.search;
}

/**
 * The status of the error a loader refused with.
 * @param router The router.
 * @returns The status, or null without an error.
 */
function refusal(router: ReturnType<typeof createMemoryRouter>): number | null {
    const error = Object.values(router.state.errors ?? {})[0];
    return isRouteErrorResponse(error) ? error.status : null;
}

/**
 * The route of the page the router ended up on.
 * @param router The router.
 * @returns The innermost matched route.
 */
function leafOf(router: ReturnType<typeof createMemoryRouter>): RouteObject {
    const match = router.state.matches.at(-1);
    if (!match) {
        throw new Error("The address matched no route.");
    }

    return match.route;
}

/**
 * Every route of the table, depth first.
 * @param routes The routes.
 * @returns The flat list.
 */
function flatten(routes: readonly RouteObject[]): RouteObject[] {
    return routes.flatMap((route) => [route, ...flatten(route.children ?? [])]);
}

afterEach(() => {
    for (const router of routers.splice(0)) {
        router.dispose();
    }

    queryClient.clear();
});

describe("route table", () => {
    it("serves the default organization from the root of the site", () => {
        expect(captured().options).toEqual({ basename: "/" });
    });

    it("loads the module of every lazy route", async () => {
        const lazy = flatten(captured().routes).filter((route) => route.lazy);
        expect(lazy.length).toBeGreaterThan(40);

        for (const route of lazy) {
            const module = await (route.lazy as () => Promise<{ Component?: unknown }>)();
            expect(typeof module.Component).toBe("function");
        }
        // Every page module is transformed and imported in turn: under a full parallel run that takes longer than one test.
    }, 90_000);
});

describe("pages of the cabinet", () => {
    const pages = [
        "/",
        "/documents",
        "/documents/new",
        "/documents/routes",
        "/documents/routes/new",
        "/documents/routes/5/edit",
        "/documents/groups",
        "/documents/reassignment",
        "/documents/overview",
        "/documents/resolutions",
        "/documents/control",
        "/documents/journals",
        "/documents/journals/5",
        "/documents/incoming/new",
        "/documents/seal-uses",
        "/documents/5",
        "/documents/5/edit",
        "/documents/5/sheet",
        "/documents/5/acquaintance/7",
        "/documents/5/protocol",
        "/contracts",
        "/deals",
        "/deals/7",
        "/counterparties",
        "/counterparties/new",
        "/counterparties/import",
        "/counterparties/7",
        "/counterparties/7/edit",
        "/appeals",
        "/appeals/new",
        "/appeals/report",
        "/appeals/7",
        "/case-files",
        "/case-files/new",
        "/case-files/long-term",
        "/case-files/acts",
        "/case-files/acts/new",
        "/case-files/acts/7",
        "/case-files/7",
        "/case-files/7/edit",
        "/chats",
        "/chats/7",
        "/news",
        "/news/manage",
        "/news/manage/new",
        "/news/manage/3",
        "/news/some-article",
        "/signing",
        "/signing/verify",
        "/structure",
        "/structure/2",
        "/exchange",
        "/exchange/5",
        "/integrations",
        "/requests",
        "/requests/new",
        "/requests/4",
        "/notifications",
        "/notifications/open/5",
        "/profile",
        "/profile/notifications",
        "/profile/security",
        "/help",
        "/help/signing",
        "/admin",
        "/admin/users",
        "/admin/users/new",
        "/admin/users/import",
        "/admin/users/9",
        "/admin/organizations",
        "/admin/organizations/fund",
        "/admin/sign-in-providers",
        "/admin/backups",
        "/admin/maintenance",
        "/admin/roles",
        "/admin/roles/new",
        "/admin/roles/3",
        "/admin/units",
        "/admin/units/new",
        "/admin/units/3",
        "/admin/unit-types",
        "/admin/unit-types/new",
        "/admin/unit-types/3",
        "/admin/document-types",
        "/admin/document-types/new",
        "/admin/document-types/packs",
        "/admin/document-types/letterheads",
        "/admin/document-types/letterheads/new",
        "/admin/document-types/letterheads/3",
        "/admin/document-types/3",
        "/admin/registration-journals",
        "/admin/registration-journals/new",
        "/admin/registration-journals/3",
        "/admin/appeal-topics",
        "/admin/non-working-days",
        "/admin/requests",
        "/admin/audit",
        "/admin/audit/platform/00000000-0000-7000-8000-000000000501",
    ];

    it.each(pages)("opens %s with its page for a user who may", async (url) => {
        signedIn(makeUser());
        const router = await open(url);

        expect(at(router)).toBe(url);
        expect(router.state.errors).toBeNull();
        const leaf = leafOf(router);
        expect(leaf.element).toBeTruthy();
        expect(leaf.path).not.toBe("*");
    });
});

describe("sign-in pages", () => {
    const accountPages = [
        "/account/login",
        "/account/login-2fa",
        "/account/login-recovery",
        "/account/setup-authenticator",
        "/account/lockout",
    ];

    it.each(accountPages)("opens %s for a visitor", async (url) => {
        signedIn(null);
        const router = await open(url);

        expect(at(router)).toBe(url);
        expect(leafOf(router).element).toBeTruthy();
    });

    it.each(accountPages)("sends a signed-in user from %s to the cabinet", async (url) => {
        signedIn(makeUser());

        expect(at(await open(url))).toBe("/");
    });

    it("opens the page of an unsubscribe link for a visitor and for a signed-in user", async () => {
        for (const user of [null, makeUser()]) {
            signedIn(user);
            const router = await open("/unsubscribe#token=abc");

            expect(at(router)).toBe("/unsubscribe");
            expect(leafOf(router).element).toBeTruthy();
        }
    });

    it("opens the public verification of a document for a visitor and for a signed-in user", async () => {
        for (const user of [null, makeUser({ photoId: null })]) {
            signedIn(user);
            for (const url of ["/verify", "/verify/ORG-0123"]) {
                const router = await open(url);

                expect(at(router)).toBe(url);
                expect(leafOf(router).element).toBeTruthy();
            }
        }
    });

    it("opens the signing by invitation, the signing of one's own file and the page about the letters to anybody", async () => {
        for (const user of [null, makeUser({ photoId: null }), makeUser()]) {
            signedIn(user);
            for (const url of ["/sign", "/sign-file", "/about-emails"]) {
                const router = await open(url);

                expect(at(router)).toBe(url);
                expect(leafOf(router).element).toBeTruthy();
            }
        }
    });

    it("opens the activation for a visitor and leads a signed-in user on", async () => {
        signedIn(null);
        expect(at(await open("/account/activate"))).toBe("/account/activate");

        signedIn(makeUser());
        expect(at(await open("/account/activate"))).toBe("/");

        signedIn(makeUser({ photoId: null }));
        expect(at(await open("/account/activate"))).toBe("/account/photo");
    });

    it("lets a signed-in user without a photo reach the photo and password pages", async () => {
        signedIn(makeUser({ photoId: null }));

        expect(at(await open("/account/photo"))).toBe("/account/photo");
        expect(at(await open("/account/change-password"))).toBe("/account/change-password");
    });

    it("sends a visitor from the account pages to the sign-in with the address to come back to", async () => {
        signedIn(null);

        expect(at(await open("/account/photo"))).toBe("/account/login?returnUrl=%2Faccount%2Fphoto");
        expect(at(await open("/account/change-password"))).toBe("/account/login?returnUrl=%2Faccount%2Fchange-password");
    });
});

describe("the page of new recovery codes", () => {
    it("stands in the first chunk, right under the root and without a guard: nothing loads it anew (review R6-C05)", async () => {
        const matches = matchRoutes(captured().routes, newRecoveryCodesPath) ?? [];

        // The root layout and the page, with neither the outlet of the signed-in pages nor the shell in between.
        expect(matches.map((match) => match.route.path)).toEqual([undefined, "profile/recovery-codes"]);
        const page = matches.at(-1)?.route;
        expect(page?.Component).toBe(NewRecoveryCodesPage);
        expect(page?.lazy).toBeUndefined();
        expect(page?.loader).toBeUndefined();

        signedIn(makeUser());
        const router = await open(newRecoveryCodesPath);
        expect(at(router)).toBe(newRecoveryCodesPath);
        expect(router.state.errors).toBeNull();
        expect(leafOf(router).path).toBe("profile/recovery-codes");
    });

    it("takes no guard from the security settings, where the page leads without codes", async () => {
        signedIn(null);

        expect(at(await open("/profile/security"))).toBe("/account/login?returnUrl=%2Fprofile%2Fsecurity");
    });
});

describe("guards in the table", () => {
    it("sends a visitor to the sign-in page with the address asked for", async () => {
        signedIn(null);

        expect(at(await open("/documents/42?tab=route"))).toBe("/account/login?returnUrl=%2Fdocuments%2F42%3Ftab%3Droute");
        expect(at(await open("/help/signing"))).toBe("/account/login?returnUrl=%2Fhelp%2Fsigning");
    });

    it("does not add a return address for the home page", async () => {
        signedIn(null);

        expect(at(await open("/"))).toBe("/account/login");
    });

    it("sends a user without a photo to the photo step", async () => {
        signedIn(makeUser({ photoId: null }));

        expect(at(await open("/chats"))).toBe("/account/photo?returnUrl=%2Fchats");
        expect(at(await open("/help"))).toBe("/account/photo?returnUrl=%2Fhelp");
    });

    it("keeps the home and the personal pages open for a user without permissions", async () => {
        signedIn(makeUser({ permissions: [] }));

        const addresses = [
            "/",
            "/news",
            "/news/some-article",
            "/notifications",
            "/profile",
            "/requests",
            "/requests/new",
            "/deals",
            "/deals/7",
            "/exchange",
            "/help",
        ];
        for (const url of addresses) {
            const router = await open(url);
            expect(at(router)).toBe(url);
            expect(router.state.errors).toBeNull();
        }
    });

    const restricted = [
        "/documents",
        "/documents/new",
        "/documents/routes",
        "/documents/routes/new",
        "/documents/groups",
        "/documents/reassignment",
        "/documents/overview",
        "/documents/resolutions",
        "/documents/control",
        "/documents/journals",
        "/documents/journals/5",
        "/documents/incoming/new",
        "/documents/seal-uses",
        "/documents/5/edit",
        "/documents/5/sheet",
        "/documents/5/acquaintance/7",
        "/documents/5/protocol",
        "/contracts",
        "/counterparties",
        "/counterparties/new",
        "/counterparties/import",
        "/counterparties/7",
        "/counterparties/7/edit",
        "/appeals",
        "/appeals/new",
        "/appeals/report",
        "/appeals/7",
        "/case-files",
        "/case-files/new",
        "/case-files/long-term",
        "/case-files/acts",
        "/case-files/acts/new",
        "/case-files/acts/7",
        "/case-files/7",
        "/case-files/7/edit",
        "/chats",
        "/news/manage",
        "/signing",
        "/structure",
        "/integrations",
        "/admin",
        "/admin/users",
        "/admin/users/new",
        "/admin/users/import",
        "/admin/users/9",
        "/admin/organizations",
        "/admin/organizations/fund",
        "/admin/sign-in-providers",
        "/admin/backups",
        "/admin/maintenance",
        "/admin/roles",
        "/admin/roles/new",
        "/admin/units",
        "/admin/unit-types/3",
        "/admin/document-types",
        "/admin/document-types/new",
        "/admin/document-types/packs",
        "/admin/document-types/letterheads",
        "/admin/document-types/letterheads/new",
        "/admin/document-types/letterheads/3",
        "/admin/document-types/3",
        "/admin/registration-journals",
        "/admin/registration-journals/new",
        "/admin/registration-journals/3",
        "/admin/appeal-topics",
        "/admin/non-working-days",
        "/admin/requests",
        "/admin/audit",
        "/admin/audit/platform/00000000-0000-7000-8000-000000000501",
    ];

    it.each(restricted)("answers 403 for %s to a user without its permission", async (url) => {
        signedIn(makeUser({ permissions: [] }));
        const router = await open(url);

        expect(at(router)).toBe(url);
        expect(refusal(router)).toBe(403);
    });

    it("lets one permission open the pages it covers and refuses the rest of the administration", async () => {
        signedIn(makeUser({ permissions: [Permissions.usersView] }));

        expect(refusal(await open("/admin"))).toBeNull();
        expect(refusal(await open("/admin/users"))).toBeNull();
        expect(refusal(await open("/admin/users/9"))).toBeNull();
        expect(refusal(await open("/admin/users/new"))).toBe(403);
        expect(refusal(await open("/admin/roles"))).toBe(403);
    });

    it("lets whoever manages documents read the journals and only a registrar add to them", async () => {
        signedIn(makeUser({ permissions: [Permissions.documentsManage] }));

        expect(refusal(await open("/documents/journals"))).toBeNull();
        expect(refusal(await open("/documents/journals/5"))).toBeNull();
        expect(refusal(await open("/documents/incoming/new"))).toBe(403);
    });

    it("lets an author read the counterparties and only their keeper change them", async () => {
        signedIn(makeUser({ permissions: [Permissions.documentsCreate] }));

        expect(refusal(await open("/counterparties"))).toBeNull();
        expect(refusal(await open("/counterparties/7"))).toBeNull();
        expect(refusal(await open("/counterparties/new"))).toBe(403);
        expect(refusal(await open("/counterparties/7/edit"))).toBe(403);
        expect(refusal(await open("/counterparties/import"))).toBe(403);
    });

    it("lets an executor open an appeal, but neither register one nor read the report", async () => {
        signedIn(makeUser({ permissions: [Permissions.documentsView] }));
        expect(refusal(await open("/appeals"))).toBeNull();
        expect(refusal(await open("/appeals/7"))).toBeNull();
        for (const url of ["/appeals/new", "/appeals/report", "/admin/appeal-topics"]) {
            expect(refusal(await open(url))).toBe(403);
        }
    });

    it("lets a reader open the cases and only whoever works with them change or destroy them", async () => {
        signedIn(makeUser({ permissions: [Permissions.documentsView] }));
        expect(refusal(await open("/case-files"))).toBeNull();
        expect(refusal(await open("/case-files/7"))).toBeNull();
        for (const url of ["/case-files/new", "/case-files/7/edit", "/case-files/acts", "/case-files/acts/new", "/case-files/long-term"]) {
            expect(refusal(await open(url))).toBe(403);
        }
    });

    it("opens the acts of destruction for whoever approves them, but not their drawing up", async () => {
        signedIn(makeUser({ permissions: [Permissions.documentsDestroy] }));

        expect(refusal(await open("/case-files/acts"))).toBeNull();
        expect(refusal(await open("/case-files/acts/7"))).toBeNull();
        expect(refusal(await open("/case-files/acts/new"))).toBe(403);
    });

    it("opens the import page for a holder of the export permission alone", async () => {
        signedIn(makeUser({ permissions: [Permissions.usersExport] }));

        expect(refusal(await open("/admin/users/import"))).toBeNull();
    });

    it("answers 403 for a news editor page without the manage permission", async () => {
        signedIn(makeUser({ permissions: [] }));

        expect(refusal(await open("/news"))).toBeNull();
        expect(refusal(await open("/news/manage/new"))).toBe(403);
    });

    // The manual's access badges must tell the truth: each permission of a module's chapter opens one of its pages, and
    // a reader without any of them is refused.
    it.each([
        ["documents", ["/documents"]],
        ["signing", ["/signing"]],
        ["chats", ["/chats"]],
        ["structure", ["/structure", "/admin/units"]],
        ["integrations", ["/integrations"]],
        ["admin", ["/admin"]],
    ])("opens the pages of the manual's chapter %s for each of its permissions and no one else", async (id, paths) => {
        const chapter = helpChapters.find((item) => item.id === id);
        expect(chapter?.permissions.length).toBeGreaterThan(0);
        for (const permission of chapter?.permissions ?? []) {
            signedIn(makeUser({ permissions: [permission] }));
            const answers = await Promise.all(paths.map(async (path) => refusal(await open(path))));
            expect(answers, `${permission} opens ${paths.join(" or ")}`).toContain(null);
        }

        signedIn(makeUser({ permissions: [] }));
        for (const path of paths) {
            expect(refusal(await open(path)), path).toBe(403);
        }
    });

    it("gives the manual's chapter of the administration the permissions that open it", () => {
        const chapter = helpChapters.find((item) => item.id === "admin");
        expect([...(chapter?.permissions ?? [])].sort()).toEqual([...adminPermissions].sort());
    });
});

describe("rendered routes", () => {
    /**
     * Renders the application's routes at an address.
     * @param url The address.
     */
    function renderAt(url: string) {
        const router = createMemoryRouter(captured().routes, { initialEntries: [url] });
        routers.push(router);
        render(
            <I18nProvider i18n={i18n}>
                <QueryClientProvider client={queryClient}>
                    <RouterProvider router={router} />
                </QueryClientProvider>
            </I18nProvider>,
        );
        return router;
    }

    it("shows the restricted view inside the layout for a forbidden page", async () => {
        signedIn(makeUser({ permissions: [] }));
        renderAt("/admin/audit");

        expect(await screen.findByRole("heading", { name: "У Вас немає доступу до цього розділу" })).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "На головну" })).toHaveAttribute("href", "/");
    });

    it("shows the not-found page for an unknown address, including the former /app addresses", async () => {
        signedIn(makeUser());
        const router = renderAt("/nowhere/at/all");

        expect(await screen.findByText("Сторінку не знайдено")).toBeInTheDocument();
        expect(leafOf(router).path).toBe("*");

        await router.navigate("/app/documents");
        expect(await screen.findByText("Сторінку не знайдено")).toBeInTheDocument();
    });

    it("renders the sign-in page of a visitor after the redirect", async () => {
        signedIn(null);
        const router = renderAt("/documents");

        await waitFor(() => expect(at(router)).toBe("/account/login?returnUrl=%2Fdocuments"));
        expect(await screen.findByRole("button", { name: /Увійти|Продовжити/ })).toBeInTheDocument();
    });
});
