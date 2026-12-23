import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import { useState, type ComponentType } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { i18n } from "@/shared/i18n/i18n";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { ManualContext } from "@/features/help/hooks/manualContext";
import { findEntry } from "@/features/help/lib/contents";
import { HelpSearch } from "./HelpSearch";

/**
 * Stands in for the loading of the pages: three small ones instead of the whole manual.
 */
const loadPages = vi.hoisted(() => vi.fn<() => Promise<ReadonlyMap<string, ComponentType>>>());
vi.mock("@/features/help/lib/pages", () => ({ loadPages }));

/**
 * The pages of the tests. Their words stand nowhere else in the manual, so the titles and summaries never match.
 */
const pages = new Map<string, ComponentType>([
    [
        "documents-sign",
        () => (
            <>
                <p>Барвінок росте першим.</p>
                <h2>Ромашка польова</h2>
                <p>Під нею живе джміль.</p>
            </>
        ),
    ],
    ["account-recovery", () => <p>Барвінки ростуть і тут.</p>],
    [
        "chats-start",
        () => (
            <>
                <p>Тут лише волошки.</p>
                <nav>Барвінок у посиланні</nav>
            </>
        ),
    ],
]);

/**
 * The title of a page as the reader sees it.
 * @param id The topic.
 * @returns The title.
 */
function titleOf(id: string): string {
    const title = findEntry(id)?.topic.title;
    return title ? i18n._(title) : id;
}

/**
 * The search with a button that opens it, as the layout of the manual has it.
 * @param props Which permissions the reader holds.
 * @returns The page.
 */
function Manual({ has }: { readonly has: (permission: string) => boolean }) {
    const [open, setOpen] = useState(false);
    return (
        <ManualContext.Provider value={{ permissionTitles: new Map(), has }}>
            <button type="button" onClick={() => setOpen(true)}>
                Відкрити пошук
            </button>
            <HelpSearch open={open} onClose={() => setOpen(false)} />
        </ManualContext.Provider>
    );
}

/**
 * Renders the manual and opens its search.
 * @param has Which permissions the reader holds; every one by default.
 * @returns The rendered page and the search field.
 */
async function openSearch(has: (permission: string) => boolean = () => true) {
    const page = renderPage(<Manual has={has} />, { path: "/help/*", url: "/help" });
    await page.user.click(await screen.findByRole("button", { name: "Відкрити пошук" }));
    return { ...page, input: await screen.findByRole("combobox", { name: "Пошук у довідці" }) };
}

beforeEach(() => {
    loadPages.mockReset();
    loadPages.mockResolvedValue(pages);
    mockApi("get", "/api/v1/permissions", []);
    mockApi("get", "/api/v1/permissions/system-roles", []);
});

describe("HelpSearch before a query", () => {
    it("offers the pages people look for most, none of them chosen yet", async () => {
        const { input } = await openSearch();

        const list = screen.getByRole("listbox", { name: "Часто шукають" });
        const options = within(list).getAllByRole("option");
        expect(options).toHaveLength(6);
        expect(options[0]).toHaveTextContent(titleOf("documents-sign"));
        expect(options.every((option) => option.getAttribute("aria-selected") === "false")).toBe(true);
        expect(input).toHaveAttribute("aria-expanded", "true");
        expect(input).toHaveAttribute("aria-autocomplete", "list");
        expect(input).toHaveAttribute("aria-controls", list.id);
        expect(input).not.toHaveAttribute("aria-activedescendant");
    });

    it("offers only the pages of what the reader may use", async () => {
        await openSearch(() => false);

        const options = within(screen.getByRole("listbox", { name: "Часто шукають" })).getAllByRole("option");
        expect(options.length).toBeGreaterThanOrEqual(5);
        const titles = options.map((option) => option.textContent).join("\n");
        expect(titles).toContain(titleOf("account-forgot"));
        expect(titles).not.toContain(titleOf("documents-create"));
    });

    it("opens an offered page with the arrows and Enter", async () => {
        const { user, input, router } = await openSearch();

        await user.type(input, "{Enter}");
        expect(router.state.location.pathname).toBe("/help");

        await user.keyboard("{ArrowDown}");
        const first = screen.getAllByRole("option")[0];
        expect(first).toHaveAttribute("aria-selected", "true");
        expect(input).toHaveAttribute("aria-activedescendant", first?.id);
        expect(input).toHaveFocus();

        await user.keyboard("{Enter}");
        await waitFor(() => expect(router.state.location.pathname).toBe("/help/documents-sign"));
    });
});

describe("HelpSearch with results", () => {
    it("shows the pages with the matched forms marked and announces how many there are", async () => {
        const { user, input } = await openSearch();
        await user.type(input, "барвінком");

        const list = await screen.findByRole("listbox", { name: "Результати пошуку" });
        const options = within(list).getAllByRole("option");
        // Equal matches keep the reading order of the manual: signing in comes before the documents.
        expect(options.map((option) => option.textContent)).toEqual([
            expect.stringContaining(titleOf("account-recovery")),
            expect.stringContaining(titleOf("documents-sign")),
        ]);
        expect(options[0]).toHaveAttribute("aria-selected", "true");
        expect(within(list).getByText("Барвінок").tagName).toBe("MARK");
        expect(within(list).getByText("Барвінки").tagName).toBe("MARK");
        expect(await screen.findByText("Знайдено сторінок: 2")).toHaveAttribute("aria-live", "polite");
    });

    it("moves through the results with the arrows, brings the chosen one into view and opens it", async () => {
        const { user, input, router } = await openSearch();
        const scrollIntoView = vi.spyOn(Element.prototype, "scrollIntoView").mockImplementation(() => undefined);
        await user.type(input, "барвінок");
        await screen.findByRole("listbox", { name: "Результати пошуку" });

        await user.keyboard("{ArrowDown}");
        expect(screen.getAllByRole("option")[1]).toHaveAttribute("aria-selected", "true");
        expect(scrollIntoView).toHaveBeenCalledWith({ block: "nearest" });
        await user.keyboard("{ArrowDown}");
        expect(screen.getAllByRole("option")[0]).toHaveAttribute("aria-selected", "true");
        await user.keyboard("{ArrowUp}{Enter}");

        await waitFor(() => expect(router.state.location.pathname).toBe("/help/account-recovery"));
        expect(screen.queryByRole("option")).not.toBeInTheDocument();
        scrollIntoView.mockRestore();
    });

    it("leads to the section a subheading names", async () => {
        const { user, input, router } = await openSearch();
        await user.type(input, "ромашки");

        const option = await screen.findByRole("option", { name: /Ромашка польова/ });
        expect(option).toHaveTextContent("Під нею живе джміль.");
        await user.click(option);
        await waitFor(() => expect(router.state.location.pathname).toBe("/help/documents-sign"));
        expect(decodeURIComponent(router.state.location.hash)).toBe("#ромашка-польова");
    });

    it("says which words it looked for instead of the misspelt ones", async () => {
        const { user, input } = await openSearch();
        await user.type(input, "волшки");

        expect(await screen.findByText("Показано результати для «волошки».")).toBeInTheDocument();
        expect(screen.getByRole("option")).toHaveTextContent(titleOf("chats-start"));
        expect(await screen.findByText("Показано результати для «волошки». Знайдено сторінок: 1")).toBeInTheDocument();
    });

    it("keeps the query when it is closed and forgets it once a page is chosen", async () => {
        const { user, input } = await openSearch();
        await user.type(input, "барвінок");
        await screen.findByRole("listbox", { name: "Результати пошуку" });

        fireEvent(screen.getByRole("dialog"), new Event("cancel", { cancelable: true }));
        await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
        await user.click(screen.getByRole("button", { name: "Відкрити пошук" }));
        expect(await screen.findByRole("combobox")).toHaveValue("барвінок");

        await user.keyboard("{Enter}");
        await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
        await user.click(screen.getByRole("button", { name: "Відкрити пошук" }));
        expect(await screen.findByRole("combobox")).toHaveValue("");
        expect(loadPages).toHaveBeenCalledTimes(1);
    });
});

describe("HelpSearch without results", () => {
    it("keeps the query, says so and offers the contents and the support", async () => {
        const { user, input } = await openSearch();
        await user.type(input, "ґґґґ");

        expect(await screen.findByText(/Нічого не знайдено\. Спробуйте/)).toBeInTheDocument();
        expect(input).toHaveValue("ґґґґ");
        expect(input).toHaveAttribute("aria-expanded", "false");
        expect(input).not.toHaveAttribute("aria-controls");
        expect(await screen.findByText("Нічого не знайдено")).toHaveAttribute("aria-live", "polite");
        expect(screen.getByRole("link", { name: "Створити звернення" })).toHaveAttribute("href", "/requests/new");

        await user.click(screen.getByRole("link", { name: "Зміст довідки" }));
        await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    });

    it("says that the pages could not be loaded and tries again", async () => {
        loadPages.mockRejectedValueOnce(new TypeError("Failed to fetch dynamically imported module"));
        const { user, input } = await openSearch();
        await user.type(input, "барвінок");

        expect(await screen.findByRole("alert")).toHaveTextContent("Не вдалося завантажити сторінки довідки.");
        await user.click(screen.getByRole("button", { name: "Спробувати ще раз" }));

        expect(await screen.findByRole("listbox", { name: "Результати пошуку" })).toBeInTheDocument();
        expect(screen.queryByRole("alert")).not.toBeInTheDocument();
        expect(input).toHaveFocus();
        expect(loadPages).toHaveBeenCalledTimes(2);
    });
});
