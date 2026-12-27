import { act, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { rememberPage } from "@/shared/lib/lastPage";
import { makeUser, type Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { HelpLayout } from "@/features/help/components/HelpLayout";
import { ManualContext } from "@/features/help/hooks/manualContext";
import { findChapter, findEntry, helpChapters, helpEntries } from "@/features/help/lib/contents";
import { headingId } from "@/features/help/lib/search";
import { HelpHomePage } from "./HelpHomePage";
import { HelpTopicPage } from "./HelpTopicPage";

/** The sources of the Ukrainian pages: the tests take their headings from there, so a page may be rewritten freely. */
const sources = import.meta.glob<string>("../content/uk/*.tsx", { query: "?raw", import: "default", eager: true });

/**
 * The subheadings of a page.
 * @param id The topic.
 * @returns Their texts.
 */
function headingsOf(id: string): string[] {
    return [...(sources[`../content/uk/${id}.tsx`] ?? "").matchAll(/<h2>([^<{]+)<\/h2>/gu)].map((match) => (match[1] ?? "").trim());
}

/**
 * Finds a page by the number of its subheadings.
 * @param fits Whether the number is the wanted one.
 * @returns The topic with the subheadings of its page.
 */
function pageWith(fits: (count: number) => boolean): { readonly id: string; readonly headings: readonly string[] } {
    const id = helpEntries.map((entry) => entry.topic.id).find((topic) => fits(headingsOf(topic).length)) ?? "";
    return { id, headings: headingsOf(id) };
}

/**
 * The permission titles the access badges show, and the standard roles the index of the search reads.
 */
function mockPermissions() {
    mockApi("get", "/api/v1/permissions", [
        { code: "documents.view", module: "Documents", title: "Мої документи", description: "" },
        { code: "documents.create", module: "Documents", title: "Створення документів", description: "" },
        { code: "users.manage", module: "Users", title: "Керування користувачами", description: "" },
    ]);
    mockApi("get", "/api/v1/permissions/system-roles", []);
}

/**
 * A page of the manual as the help layout shows it to a reader.
 * @param granted Whether the reader holds the permissions of the page.
 * @returns The page inside the manual context.
 */
function topicPage(granted = true) {
    const titles = new Map([["documents.create", "Створення документів"]]);
    return (
        <ManualContext.Provider value={{ permissionTitles: titles, has: () => granted }}>
            <HelpTopicPage />
        </ManualContext.Provider>
    );
}

/**
 * Opens the whole manual: the layout with its pages, as the router of the cabinet has them.
 * @param url The address.
 * @returns The rendered page.
 */
function renderManual(url: string) {
    mockPermissions();
    return renderPage(null, {
        path: "/",
        url,
        routes: [
            {
                path: "/help",
                element: <HelpLayout />,
                children: [
                    { index: true, element: <HelpHomePage /> },
                    { path: ":topicId", element: <HelpTopicPage /> },
                ],
            },
        ],
    });
}

beforeEach(() => {
    sessionStorage.clear();
});

afterEach(() => {
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
});

describe("HelpHomePage", () => {
    it("shows a card for every chapter, which leads to its page and lists no topics", async () => {
        renderPage(<HelpHomePage />, { path: "/help" });

        expect(await screen.findByRole("heading", { level: 1, name: "Довідка" })).toBeInTheDocument();
        const chapters = within(screen.getByRole("region", { name: "Розділи" }));
        expect(chapters.getAllByRole("link")).toHaveLength(helpChapters.length);
        expect(chapters.getByRole("link", { name: "Документи" })).toHaveAttribute("href", "/help/documents");

        const documents = chapters.getByRole("link", { name: "Документи" }).closest("li") as HTMLElement;
        const chapter = findChapter("documents");
        expect(within(documents).getByText(chapter?.summary.message ?? "")).toBeInTheDocument();
        expect(documents).toHaveTextContent(new RegExp(`${String(chapter?.topics.length ?? 0)} тем`, "u"));
    });

    it("marks the chapters the reader has no permission for", async () => {
        // The page stands outside the help layout here, so the reader holds no permission.
        renderPage(<HelpHomePage />, { path: "/help" });

        const chapters = within(await screen.findByRole("region", { name: "Розділи" }));
        const cardOf = (name: string) => within(chapters.getByRole("link", { name }).closest("li") as HTMLElement);
        expect(cardOf("Документи").getByLabelText("Потрібен дозвіл")).toBeInTheDocument();
        expect(cardOf("Початок роботи").queryByLabelText("Потрібен дозвіл")).not.toBeInTheDocument();
    });

    it("offers the pages to start with that the reader can use", async () => {
        renderPage(<HelpHomePage />, { path: "/help" });

        const start = within(await screen.findByRole("region", { name: "З чого почати" }));
        const links = start.getAllByRole("link").map((link) => link.getAttribute("href"));
        expect(links).toContain("/help/requests-new");
        expect(links).not.toContain("/help/documents-create");
    });

    it("opens the page of an anchor of the former one-page manual", async () => {
        renderPage(<HelpHomePage />, { path: "/help", url: "/help#documents-sign" });

        expect(await navigatedTo()).toBe("/help/documents-sign");
    });

    it("ignores an unknown anchor", async () => {
        renderPage(<HelpHomePage />, { path: "/help", url: "/help#nothing" });

        expect(await screen.findByRole("heading", { level: 1, name: "Довідка" })).toBeInTheDocument();
    });

    it("opens with an anchor cut off in the middle", async () => {
        renderPage(<HelpHomePage />, { path: "/help", url: "/help#%D0" });

        expect(await screen.findByRole("heading", { level: 1, name: "Довідка" })).toBeInTheDocument();
    });
});

describe("HelpChapterPage", () => {
    it("lists the topics of the chapter with their summaries", async () => {
        renderPage(topicPage(), { path: "/help/:topicId", url: "/help/documents" });

        expect(await screen.findByRole("heading", { level: 1, name: "Документи" })).toBeInTheDocument();
        const breadcrumbs = within(screen.getByRole("navigation", { name: "Навігаційний ланцюжок" }));
        expect(breadcrumbs.getByRole("link", { name: "Довідка" })).toHaveAttribute("href", "/help");
        for (const topic of findChapter("documents")?.topics ?? []) {
            const link = screen.getByRole("link", { name: topic.title.message });
            expect(link).toHaveAttribute("href", `/help/${topic.id}`);
            expect(within(link.closest("li") as HTMLElement).getByText(topic.summary.message ?? "")).toBeInTheDocument();
        }

        expect(screen.queryByText(/Потрібен дозвіл/)).not.toBeInTheDocument();
        expect(screen.queryByLabelText("Потрібен дозвіл")).not.toBeInTheDocument();
    });

    it("leads to the chapters beside it", async () => {
        renderPage(topicPage(), { path: "/help/:topicId", url: "/help/account" });

        const neighbours = within(await screen.findByRole("navigation", { name: "Попередня й наступна сторінки" }));
        expect(neighbours.getByRole("link", { name: /^Назад/ })).toHaveAttribute("href", "/help/intro");
        expect(neighbours.getByRole("link", { name: /^Далі/ })).toHaveAttribute("href", "/help/home");
    });

    it("names the missing permission and marks the topics", async () => {
        renderPage(topicPage(false), { path: "/help/:topicId", url: "/help/documents" });

        expect(await screen.findByText(/^Потрібен дозвіл: /)).toBeInTheDocument();
        expect(screen.getAllByLabelText("Потрібен дозвіл")).toHaveLength(findChapter("documents")?.topics.length ?? 0);
    });
});

describe("HelpTopicPage", { timeout: 45_000 }, () => {
    it("loads the page with its breadcrumbs, summary and neighbours, and no badge for who may use the feature", async () => {
        renderPage(topicPage(), { path: "/help/:topicId", url: "/help/documents-create" });

        expect(await screen.findByRole("heading", { level: 1, name: "Створення документа" })).toBeInTheDocument();
        expect(screen.getByText(findEntry("documents-create")?.topic.summary.message ?? "")).toBeInTheDocument();
        const breadcrumbs = within(screen.getByRole("navigation", { name: "Навігаційний ланцюжок" }));
        expect(breadcrumbs.getByRole("link", { name: "Довідка" })).toHaveAttribute("href", "/help");
        expect(breadcrumbs.getByRole("link", { name: "Документи" })).toHaveAttribute("href", "/help/documents");
        expect(screen.queryByText(/Потрібен дозвіл/)).not.toBeInTheDocument();

        const neighbours = within(screen.getByRole("navigation", { name: "Попередня й наступна сторінки" }));
        expect(neighbours.getByRole("link", { name: /^Назад/ })).toHaveAttribute("href", "/help/documents-lifecycle");
        expect(neighbours.getByRole("link", { name: /^Далі/ })).toHaveAttribute("href", "/help/documents-capture");
        expect(screen.getByText("Не знайшли відповіді?")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Створити звернення" })).toHaveAttribute("href", "/requests/new");
    });

    it("gives the subheadings anchors and lists them beside the text and in a folded panel above it", async () => {
        const { id, headings } = pageWith((count) => count >= 3);
        renderPage(topicPage(), { path: "/help/:topicId", url: `/help/${id}` });

        const toc = await screen.findByRole("navigation", { name: "На цій сторінці" }, { timeout: 30_000 });
        const addresses = headings.map((heading) => `/help/${id}#${headingId(heading)}`);
        // A folded panel hides its links from the roles.
        const linksOf = (element: HTMLElement) => [...element.querySelectorAll("a")].map((link) => link.getAttribute("href"));
        expect(linksOf(toc)).toEqual(addresses);
        expect(screen.getByRole("heading", { level: 2, name: headings[0] })).toHaveAttribute("id", headingId(headings[0] ?? ""));

        const panel = screen
            .getAllByText("На цій сторінці")
            .map((title) => title.closest("details"))
            .find((details) => details !== null) as HTMLElement;
        expect(panel).not.toHaveAttribute("open");
        expect(linksOf(panel)).toEqual(addresses);
    });

    it("shows no “On this page” on a page with fewer than three subheadings", async () => {
        const { id, headings } = pageWith((count) => count === 1 || count === 2);
        renderPage(topicPage(), { path: "/help/:topicId", url: `/help/${id}` });

        const heading = await screen.findByRole("heading", { level: 2, name: headings[0] }, { timeout: 30_000 });
        await waitFor(() => expect(heading).toHaveAttribute("id"));
        expect(screen.queryByText("На цій сторінці")).not.toBeInTheDocument();
    });

    it("lists the subheadings that come from the server", async () => {
        const permissions: Schemas["PermissionDto"][] = [
            { code: "documents.view", module: "Documents", title: "Мої документи", description: "" },
            { code: "chats.use", module: "Chats", title: "Спілкування", description: "" },
            { code: "users.manage", module: "Users", title: "Керування користувачами", description: "" },
        ];
        mockApi("get", "/api/v1/permissions", permissions);
        renderPage(topicPage(), { path: "/help/:topicId", url: "/help/roles-permissions" });

        const toc = within(await screen.findByRole("navigation", { name: "На цій сторінці" }, { timeout: 30_000 }));
        expect(toc.getByRole("link", { name: "Документообіг" })).toBeInTheDocument();
        expect(toc.getByRole("link", { name: "Чати" })).toBeInTheDocument();
    });

    it("marks the last section as current at the end of the page", async () => {
        const { id, headings } = pageWith((count) => count >= 3);
        renderPage(topicPage(), { path: "/help/:topicId", url: `/help/${id}` });
        const toc = within(await screen.findByRole("navigation", { name: "На цій сторінці" }, { timeout: 30_000 }));

        // Every heading is below the reading line: only the end of the page makes the last one current.
        vi.spyOn(Element.prototype, "getBoundingClientRect").mockReturnValue(new DOMRect(0, 600, 100, 20));
        vi.spyOn(Element.prototype, "scrollHeight", "get").mockReturnValue(5000);
        const scrollTo = (y: number) => {
            vi.stubGlobal("scrollY", y);
            act(() => {
                window.dispatchEvent(new Event("scroll"));
            });
        };
        scrollTo(1000);
        expect(toc.getAllByRole("link").filter((link) => link.hasAttribute("aria-current"))).toEqual([]);

        scrollTo(5000 - window.innerHeight);
        expect(toc.getByRole("link", { name: headings.at(-1) })).toHaveAttribute("aria-current", "location");
    });

    it("scrolls to the section of the address and gives it the focus", async () => {
        const scrolled = vi.spyOn(Element.prototype, "scrollIntoView");
        const { id, headings } = pageWith((count) => count >= 3);
        const [first = "", second = ""] = headings;
        const { user } = renderPage(topicPage(), {
            path: "/help/:topicId",
            url: `/help/${id}#${encodeURIComponent(headingId(second))}`,
        });

        const heading = await screen.findByRole("heading", { level: 2, name: second }, { timeout: 30_000 });
        await waitFor(() => expect(heading).toHaveFocus());
        expect(scrolled.mock.contexts).toContain(heading);

        await user.click(within(screen.getByRole("navigation", { name: "На цій сторінці" })).getByRole("link", { name: first }));
        await waitFor(() => expect(screen.getByRole("heading", { level: 2, name: first })).toHaveFocus());
    });

    it("names the permission a reader lacks", async () => {
        renderPage(topicPage(false), { path: "/help/:topicId", url: "/help/documents-create" });

        expect(await screen.findByText("Потрібен дозвіл: «Створення документів»")).toBeInTheDocument();
    });

    it("says the page does not exist for an unknown topic", async () => {
        renderPage(topicPage(), { path: "/help/:topicId", url: "/help/no-such-page" });

        expect(await screen.findByRole("heading", { level: 1, name: "Такої сторінки в довідці немає" })).toBeInTheDocument();
        expect(screen.getByText("Можливо, посилання застаріло. Скористайтеся пошуком або відкрийте зміст довідки.")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До огляду довідки" })).toHaveAttribute("href", "/help");
    });

    it("has no previous page on the first topic", async () => {
        renderPage(topicPage(), { path: "/help/:topicId", url: "/help/intro-about" });

        const neighbours = within(await screen.findByRole("navigation", { name: "Попередня й наступна сторінки" }));
        expect(neighbours.queryByRole("link", { name: /^Назад/ })).not.toBeInTheDocument();
        expect(neighbours.getByRole("link", { name: /^Далі/ })).toBeInTheDocument();
    });
});

describe("HelpLayout", { timeout: 45_000 }, () => {
    it("leads back to the page of the cabinet the user left, with its view", async () => {
        mockPermissions();
        rememberPage({ path: "/documents", state: { view: "scope=Authored" } });
        const { user, router } = renderPage(<HelpLayout />, { path: "/help" });

        await user.click(await screen.findByRole("button", { name: "Повернутися до кабінету" }));

        expect(await navigatedTo()).toBe("/documents");
        expect(router.state.location.state).toEqual({ view: "scope=Authored" });
    });

    it("leads to the home page when the last page is unknown or unsafe", async () => {
        mockPermissions();
        rememberPage({ path: "//evil.example", state: null });
        const { user } = renderPage(<HelpLayout />, { path: "/help", routes: [{ path: "/", element: <p>home</p> }] });

        await user.click(await screen.findByRole("button", { name: "Повернутися до кабінету" }));

        expect(await screen.findByText("home")).toBeInTheDocument();
    });

    it("links every chapter to its page, unfolds the one of the open page and folds on demand", async () => {
        mockPermissions();
        const { user } = renderPage(<HelpLayout />, { path: "/help/:topicId", url: "/help/documents-sign" });

        const nav = within(await screen.findByRole("navigation", { name: "Зміст довідки" }));
        expect(nav.getByRole("link", { name: "Документи" })).toHaveAttribute("href", "/help/documents");
        const documents = nav.getByRole("button", { name: "Теми розділу «Документи»" });
        expect(documents).toHaveAttribute("aria-expanded", "true");
        expect(nav.getByRole("link", { name: /^Підписання документа/ })).toHaveAttribute("aria-current", "page");
        const news = nav.getByRole("button", { name: "Теми розділу «Новини»" });
        expect(news).toHaveAttribute("aria-expanded", "false");

        await user.click(documents);
        expect(documents).toHaveAttribute("aria-expanded", "false");
        await user.click(news);
        expect(news).toHaveAttribute("aria-expanded", "true");
    });

    it("scrolls only the contents to the current page", async () => {
        mockPermissions();
        const scrolled = vi.spyOn(Element.prototype, "scrollIntoView");
        vi.spyOn(Element.prototype, "getBoundingClientRect").mockImplementation(function (this: Element) {
            return this.tagName === "NAV" ? new DOMRect(0, 0, 300, 600) : new DOMRect(0, 1000, 300, 40);
        });
        const moved = vi.spyOn(Element.prototype, "scrollTop", "set");
        renderPage(<HelpLayout />, { path: "/help/:topicId", url: "/help/documents-sign" });

        const nav = await screen.findByRole("navigation", { name: "Зміст довідки" });
        await waitFor(() => expect(moved.mock.contexts).toContain(nav));
        expect(scrolled).not.toHaveBeenCalled();
    });

    it("marks the pages of features the reader cannot use", async () => {
        mockPermissions();
        renderPage(<HelpLayout />, {
            path: "/help/:topicId",
            url: "/help/admin-overview",
            user: makeUser({ permissions: ["documents.view"] }),
        });

        const nav = within(await screen.findByRole("navigation", { name: "Зміст довідки" }));
        expect(
            within(nav.getByRole("link", { name: /Створення облікового запису/ })).getByLabelText("Потрібен дозвіл"),
        ).toBeInTheDocument();
        // A page without permissions of its own needs those of its chapter, as its access badge says.
        expect(
            within(nav.getByRole("link", { name: /Межі повноважень адміністраторів/ })).getByLabelText("Потрібен дозвіл"),
        ).toBeInTheDocument();
    });

    it("leaves the pages of a chapter the reader may use without a lock", async () => {
        mockPermissions();
        renderPage(<HelpLayout />, {
            path: "/help/:topicId",
            url: "/help/documents-list",
            user: makeUser({ permissions: ["documents.view"] }),
        });

        const nav = within(await screen.findByRole("navigation", { name: "Зміст довідки" }));
        expect(within(nav.getByRole("link", { name: /Реєстр документів/ })).queryByLabelText("Потрібен дозвіл")).toBeNull();
        expect(within(nav.getByRole("link", { name: /Створення документа/ })).getByLabelText("Потрібен дозвіл")).toBeInTheDocument();
    });

    it("gives the focus to the title of the next page, not to that of the first one", async () => {
        const { user } = renderManual("/help/documents");
        const title = await screen.findByRole("heading", { level: 1, name: "Документи" });
        expect(title).not.toHaveFocus();

        await user.click(within(screen.getByRole("main")).getByRole("link", { name: "Створення документа" }));

        const next = await screen.findByRole("heading", { level: 1, name: "Створення документа" });
        await waitFor(() => expect(next).toHaveFocus());
    });

    it("opens the contents in a drawer on the current page and gives the focus back after Escape", async () => {
        const { user } = renderManual("/help/documents");
        const opener = await screen.findByRole("button", { name: "Зміст довідки" });
        expect(opener).toHaveAttribute("aria-expanded", "false");

        await user.click(opener);
        const drawer = await screen.findByRole("dialog", { name: "Зміст довідки" });
        expect(opener).toHaveAttribute("aria-expanded", "true");
        expect(within(drawer).getByRole("link", { name: "Документи" })).toHaveFocus();

        // The browser turns Escape into this event of a modal dialog.
        fireEvent(drawer, new Event("cancel", { cancelable: true }));
        await waitFor(() => expect(screen.queryByRole("dialog", { name: "Зміст довідки" })).not.toBeInTheDocument());
        expect(opener).toHaveFocus();
        expect(opener).toHaveAttribute("aria-expanded", "false");
    });

    it("closes the drawer when a page is chosen in it", async () => {
        const { user } = renderManual("/help/documents");
        await user.click(await screen.findByRole("button", { name: "Зміст довідки" }));
        const drawer = await screen.findByRole("dialog", { name: "Зміст довідки" });

        await user.click(within(drawer).getByRole("link", { name: "Новини" }));

        const title = await screen.findByRole("heading", { level: 1, name: "Новини" });
        await waitFor(() => expect(title).toHaveFocus());
        expect(screen.queryByRole("dialog", { name: "Зміст довідки" })).not.toBeInTheDocument();
    });

    it("opens the search from the field of the start page", async () => {
        const { user } = renderManual("/help");

        await user.click(await screen.findByRole("button", { name: /Що Ви хочете зробити/ }));

        expect(await screen.findByRole("combobox")).toBeInTheDocument();
    });

    it("leaves the slash key to the browser", async () => {
        renderManual("/help");
        await screen.findByRole("button", { name: "Повернутися до кабінету" });

        // fireEvent answers false when the page took the key.
        expect(fireEvent.keyDown(document.body, { key: "/" })).toBe(true);
        expect(screen.queryByRole("combobox")).not.toBeInTheDocument();
    });

    it("opens the search with the same keys of the Ukrainian layout", async () => {
        mockPermissions();
        renderPage(<HelpLayout />, { path: "/help" });
        await screen.findByRole("button", { name: "Повернутися до кабінету" });

        fireEvent.keyDown(window, { key: "л", code: "KeyK", ctrlKey: true });

        expect(await screen.findByRole("combobox")).toBeInTheDocument();
    });

    it("opens the search with Ctrl + K, finds pages and opens the chosen one at its section", async () => {
        mockPermissions();
        const { user } = renderPage(<HelpLayout />, { path: "/help" });
        await screen.findByRole("button", { name: "Повернутися до кабінету" });

        fireEvent.keyDown(window, { key: "k", ctrlKey: true });
        const input = await screen.findByRole("combobox");
        expect(screen.getByRole("listbox", { name: "Часто шукають" })).toBeInTheDocument();

        await user.type(input, "резервний код");
        // The index renders every page once: slow while the whole suite runs in parallel.
        const results = await screen.findByRole("listbox", { name: "Результати пошуку" }, { timeout: 30_000 });
        const first = within(results).getAllByRole("option")[0];
        expect(first).toHaveAttribute("aria-selected", "true");
        expect(first).toHaveTextContent("Вхід за резервним кодом");

        await user.keyboard("{Enter}");
        expect(await navigatedTo()).toMatch(/^\/help\/account-recovery/);
    });

    it("says when nothing is found and moves through results with the arrows", async () => {
        mockPermissions();
        const { user } = renderPage(<HelpLayout />, { path: "/help" });

        await user.click(await screen.findByRole("button", { name: /Пошук у довідці/ }));
        const input = await screen.findByRole("combobox");
        await user.type(input, "ґґґґ неіснуюче");
        expect(await screen.findByText(/Нічого не знайдено/, {}, { timeout: 30_000 })).toBeInTheDocument();
        expect(
            within(screen.getByRole("dialog", { name: "Пошук у довідці" })).getByRole("link", { name: "Створити звернення" }),
        ).toHaveAttribute("href", "/requests/new");

        await user.clear(input);
        await user.type(input, "документ");
        const options = await waitFor(
            () => {
                const found = screen.getAllByRole("option");
                expect(found.length).toBeGreaterThan(1);
                return found;
            },
            { timeout: 30_000 },
        );
        await user.keyboard("{ArrowDown}");
        expect(options[1]).toHaveAttribute("aria-selected", "true");
        await user.keyboard("{ArrowUp}{ArrowUp}");
        expect(screen.getAllByRole("option").at(-1)).toHaveAttribute("aria-selected", "true");
    });
});
