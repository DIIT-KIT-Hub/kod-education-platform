import { I18nProvider } from "@lingui/react";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { FileText } from "lucide-react";
import { createContext, use, useState, type ReactNode } from "react";
import { createMemoryRouter, Link, RouterProvider } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import { i18n } from "@/shared/i18n/i18n";
import { navigatedTo, renderPage } from "@/test/render";
import { forgetColumnWidths } from "@/shared/lib/columnWidths";
import { useGridState } from "@/shared/lib/gridView";
import { DataGrid, GridPrimary, type GridColumn, type ListColumn } from "./DataGrid";
import { Pagination, pageWindow } from "./Pagination";
import { SearchInput } from "./SearchInput";
import { Select } from "./Select";
import { Tab, Tabs } from "./Tabs";
import { Timeline, TimelineItem } from "./Timeline";

/** The options of the drop-down tests. */
const options = [
    { value: "", label: "Усі" },
    { value: "draft", label: "Чернетка" },
    { value: "signing", label: "На підписанні", disabled: true },
    { value: "signed", label: "Підписано" },
    { value: "archived", label: "Архів" },
];

/**
 * A drop-down list that keeps its value.
 * @param props The change callback.
 * @returns The list.
 */
function Harness({ onChange }: { readonly onChange: (value: string) => void }) {
    const [value, setValue] = useState("");
    return (
        <Select
            aria-label="Статус"
            options={options}
            value={value}
            onChange={(next) => {
                setValue(next);
                onChange(next);
            }}
        />
    );
}

afterEach(() => vi.useRealTimers());

describe("Select", () => {
    it("opens with the mouse and takes the clicked option", async () => {
        const onChange = vi.fn();
        const user = userEvent.setup();
        render(<Harness onChange={onChange} />);
        const combobox = screen.getByRole("combobox", { name: "Статус" });

        await user.click(combobox);
        expect(combobox).toHaveAttribute("aria-expanded", "true");
        await user.click(screen.getByRole("option", { name: "Архів" }));

        expect(onChange).toHaveBeenCalledWith("archived");
        expect(combobox).toHaveTextContent("Архів");
        expect(combobox).toHaveAttribute("aria-expanded", "false");
    });

    it("moves with the arrows past disabled options and chooses with Enter", async () => {
        const onChange = vi.fn();
        const user = userEvent.setup();
        render(<Harness onChange={onChange} />);
        const combobox = screen.getByRole("combobox", { name: "Статус" });

        await user.tab();
        expect(combobox).toHaveFocus();
        await user.keyboard("{ArrowDown}{ArrowDown}{ArrowDown}");
        expect(combobox.getAttribute("aria-activedescendant")).toBe(screen.getByRole("option", { name: "Підписано" }).id);
        await user.keyboard("{Enter}");

        expect(onChange).toHaveBeenLastCalledWith("signed");
    });

    it("jumps to the first and last options and closes with Escape without choosing", async () => {
        const onChange = vi.fn();
        const user = userEvent.setup();
        render(<Harness onChange={onChange} />);
        const combobox = screen.getByRole("combobox", { name: "Статус" });

        await user.tab();
        await user.keyboard("{Enter}{End}");
        expect(combobox.getAttribute("aria-activedescendant")).toBe(screen.getByRole("option", { name: "Архів" }).id);
        await user.keyboard("{Home}");
        expect(combobox.getAttribute("aria-activedescendant")).toBe(screen.getByRole("option", { name: "Усі" }).id);
        await user.keyboard("{Escape}");

        expect(combobox).toHaveAttribute("aria-expanded", "false");
        expect(onChange).not.toHaveBeenCalled();
    });

    it("finds an option by its first letters", async () => {
        const onChange = vi.fn();
        const user = userEvent.setup();
        render(<Harness onChange={onChange} />);

        await user.tab();
        await user.keyboard("{ArrowDown}а{Enter}");

        expect(onChange).toHaveBeenLastCalledWith("archived");
    });

    it("marks the chosen and the disabled options", async () => {
        const user = userEvent.setup();
        render(<Select aria-label="Статус" options={options} value="draft" onChange={vi.fn()} />);

        await user.click(screen.getByRole("combobox", { name: "Статус" }));

        expect(screen.getByRole("option", { name: "Чернетка" })).toHaveAttribute("aria-selected", "true");
        expect(screen.getByRole("option", { name: "На підписанні" })).toHaveAttribute("aria-disabled", "true");
    });

    it("shows the placeholder without a value and does not open when disabled", async () => {
        const user = userEvent.setup();
        render(
            <Select aria-label="Роль" options={[{ value: "a", label: "А" }]} value="" placeholder="Оберіть…" disabled onChange={vi.fn()} />,
        );
        const combobox = screen.getByRole("combobox", { name: "Роль" });

        expect(combobox).toHaveTextContent("Оберіть…");
        await user.click(combobox);
        expect(combobox).toHaveAttribute("aria-expanded", "false");
    });
});

/** The control under test, for the page of its router. */
const Control = createContext<ReactNode>(null);

/**
 * The page the control stands on.
 * @returns The control.
 */
function ControlPage() {
    return use(Control);
}

/**
 * Gives a control its translations (the search field's clear button is translated) and a router with a page that never
 * finishes loading at `/slow`.
 * @param props The control.
 * @returns The control on a page of its own.
 */
function Routed({ children }: { readonly children: ReactNode }) {
    const [router] = useState(() =>
        createMemoryRouter([
            { path: "/", Component: ControlPage },
            { path: "/slow", loader: () => new Promise<null>(() => undefined), element: null },
        ]),
    );
    return (
        <I18nProvider i18n={i18n}>
            <Control value={children}>
                <RouterProvider router={router} />
            </Control>
        </I18nProvider>
    );
}

describe("SearchInput", () => {
    it("searches a moment after typing stops, with the text trimmed", async () => {
        // The fake clock also follows the real one: the testing library waits on a timer between the keystrokes.
        vi.useFakeTimers({ shouldAdvanceTime: true });
        const onSearch = vi.fn();
        const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
        render(<SearchInput value="" onSearch={onSearch} placeholder="Пошук" />, { wrapper: Routed });

        await user.type(screen.getByRole("searchbox", { name: "Пошук" }), "  наказ ");
        expect(onSearch).not.toHaveBeenCalled();
        act(() => {
            vi.advanceTimersByTime(400);
        });

        // Once for the whole text, not once per keystroke.
        expect(onSearch).toHaveBeenCalledExactlyOnceWith("наказ");
    });

    it("does not search once the person has chosen a page: a late search would bring them back", async () => {
        vi.useFakeTimers({ shouldAdvanceTime: true });
        const onSearch = vi.fn();
        const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
        render(
            <>
                <SearchInput value="" onSearch={onSearch} placeholder="Пошук" />
                <Link to="/slow">Наказ</Link>
            </>,
            { wrapper: Routed },
        );

        await user.type(screen.getByRole("searchbox", { name: "Пошук" }), "на");
        await user.click(screen.getByRole("link", { name: "Наказ" }));
        act(() => {
            vi.advanceTimersByTime(1000);
        });

        expect(onSearch).not.toHaveBeenCalled();
    });

    it("waits anew after a click, so that a chosen row opens before the search", () => {
        vi.useFakeTimers();
        const onSearch = vi.fn();
        render(<SearchInput value="" onSearch={onSearch} placeholder="Пошук" />, { wrapper: Routed });
        fireEvent.change(screen.getByRole("searchbox"), { target: { value: "наказ" } });

        act(() => {
            vi.advanceTimersByTime(300);
        });
        fireEvent.click(document.body);
        act(() => {
            vi.advanceTimersByTime(300);
        });
        expect(onSearch).not.toHaveBeenCalled();

        // A click that led nowhere only puts the search off.
        act(() => {
            vi.advanceTimersByTime(100);
        });
        expect(onSearch).toHaveBeenCalledExactlyOnceWith("наказ");
    });

    it("searches at once on Enter", async () => {
        const onSearch = vi.fn();
        const user = userEvent.setup();
        render(<SearchInput value="" onSearch={onSearch} placeholder="Пошук" />, { wrapper: Routed });

        await user.type(screen.getByRole("searchbox", { name: "Пошук" }), "акт{Enter}");

        expect(onSearch).toHaveBeenCalledExactlyOnceWith("акт");
    });

    it("does not search again for the value it already shows and follows a new value from outside", () => {
        vi.useFakeTimers();
        const onSearch = vi.fn();
        const { rerender } = render(<SearchInput value="акт" onSearch={onSearch} placeholder="Пошук" />, { wrapper: Routed });

        act(() => {
            vi.advanceTimersByTime(1000);
        });
        expect(onSearch).not.toHaveBeenCalled();
        rerender(<SearchInput value="наказ" onSearch={onSearch} placeholder="Пошук" />);

        expect(screen.getByRole("searchbox", { name: "Пошук" })).toHaveValue("наказ");
        act(() => {
            vi.advanceTimersByTime(1000);
        });
        expect(onSearch).not.toHaveBeenCalled();
    });

    it("keeps what was typed after a search came back as the value", () => {
        vi.useFakeTimers();
        const onSearch = vi.fn();
        const { rerender } = render(<SearchInput value="" onSearch={onSearch} placeholder="Пошук" />, { wrapper: Routed });
        const field = screen.getByRole("searchbox");
        fireEvent.change(field, { target: { value: "Іван " } });
        act(() => {
            vi.advanceTimersByTime(400);
        });
        expect(onSearch).toHaveBeenCalledExactlyOnceWith("Іван");

        rerender(<SearchInput value="Іван" onSearch={onSearch} placeholder="Пошук" />);
        expect(field).toHaveValue("Іван ");

        // A search from elsewhere (the back button) is shown.
        rerender(<SearchInput value="" onSearch={onSearch} placeholder="Пошук" />);
        expect(field).toHaveValue("");
    });

    it("clears the text with its own button or Escape and searches for everything at once", async () => {
        const onSearch = vi.fn();
        const user = userEvent.setup();
        render(<SearchInput value="акт" onSearch={onSearch} placeholder="Пошук" />, { wrapper: Routed });
        const field = screen.getByRole("searchbox", { name: "Пошук" });

        await user.click(screen.getByRole("button", { name: "Очистити пошук" }));
        expect(field).toHaveValue("");
        expect(field).toHaveFocus();
        expect(onSearch).toHaveBeenCalledExactlyOnceWith("");
        expect(screen.queryByRole("button", { name: "Очистити пошук" })).not.toBeInTheDocument();

        await user.type(field, "наказ{Escape}");
        expect(field).toHaveValue("");
        expect(onSearch).toHaveBeenLastCalledWith("");
    });
});

describe("Pagination", () => {
    it.each([
        [1, 1, [1]],
        [1, 5, [1, 2, 3, 4, 5]],
        [5, 20, [1, 2, 3, 4, 5, 6, 7, null, 20]],
        [10, 20, [1, null, 8, 9, 10, 11, 12, null, 20]],
        [1, 20, [1, 2, 3, null, 20]],
        [20, 20, [1, null, 18, 19, 20]],
    ])("shows a window of pages around page %i of %i", (page, total, expected) => {
        expect(pageWindow(page, total)).toEqual(expected);
    });

    it("summarizes the rows and keeps the other view values in the page links", async () => {
        const { router, user } = renderPage(<Pagination page={2} pageSize={20} totalCount={45} />, {
            path: "/list",
            state: { view: "search=акт&page=2" },
        });

        expect(screen.getByText("21–40 з 45")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "2" })).toHaveAttribute("aria-current", "page");
        await user.click(screen.getByRole("link", { name: "Наступна сторінка" }));

        expect(router.state.location.state).toMatchObject({ view: "search=%D0%B0%D0%BA%D1%82&page=3" });
    });

    it("shows the start of its own list when a page is chosen, not the top of the page", async () => {
        const scroll = vi.spyOn(Element.prototype, "scrollIntoView").mockImplementation(() => undefined);
        const { user } = renderPage(
            <section aria-label="Список">
                <Pagination page={2} pageSize={20} totalCount={45} />
            </section>,
            { path: "/list" },
        );
        const list = screen.getByRole("region", { name: "Список" });
        list.getBoundingClientRect = () => new DOMRect(0, -900, 100, 1200);

        await user.click(screen.getByRole("link", { name: "Наступна сторінка" }));

        expect(scroll.mock.contexts).toEqual([list]);
        scroll.mockRestore();
    });

    it("disables the previous page on the first page and the next one on the last", () => {
        const first = renderPage(<Pagination page={1} pageSize={20} totalCount={45} />, { path: "/list" });
        expect(screen.getByRole("link", { name: "Попередня сторінка" })).toHaveAttribute("aria-disabled", "true");
        expect(screen.getByRole("link", { name: "Наступна сторінка" })).not.toHaveAttribute("aria-disabled");
        first.unmount();

        renderPage(<Pagination page={3} pageSize={20} totalCount={45} />, { path: "/list" });
        expect(screen.getByText("41–45 з 45")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Наступна сторінка" })).toHaveAttribute("aria-disabled", "true");
    });

    it("adds no history entry for a disabled page link", () => {
        const { router } = renderPage(<Pagination page={1} pageSize={20} totalCount={45} />, {
            path: "/list",
            state: { view: "search=акт" },
        });

        fireEvent.click(screen.getByRole("link", { name: "Попередня сторінка" }));

        expect(router.state.location.state).toEqual({ view: "search=акт" });
    });

    it("shows no page links for a single page", () => {
        renderPage(<Pagination page={1} pageSize={20} totalCount={15} />, { path: "/list" });

        expect(screen.getByText("1–15 з 15")).toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "Наступна сторінка" })).not.toBeInTheDocument();
    });

    it("shows nothing while everything fits on the smallest page", () => {
        const short = renderPage(<Pagination page={1} pageSize={20} totalCount={5} />, { path: "/list" });
        expect(screen.queryByRole("navigation", { name: "Сторінки" })).not.toBeInTheDocument();
        short.unmount();

        const fixed = renderPage(<Pagination page={1} pageSize={5} totalCount={5} pageSizes={null} />, { path: "/list" });
        expect(screen.queryByRole("navigation", { name: "Сторінки" })).not.toBeInTheDocument();
        fixed.unmount();

        // Six rows on a page of twenty: a smaller page is still a choice.
        renderPage(<Pagination page={1} pageSize={20} totalCount={6} />, { path: "/list" });
        expect(screen.getByRole("navigation", { name: "Сторінки" })).toBeInTheDocument();
    });
});

describe("Timeline", () => {
    it("is an ordered list, or a plain one when nobody waits for anybody", () => {
        const step = (
            <TimelineItem state="current" marker={1}>
                Підписант
            </TimelineItem>
        );
        const view = render(<Timeline>{step}</Timeline>);
        expect(screen.getByRole("list").tagName).toBe("OL");

        view.rerender(<Timeline unordered>{step}</Timeline>);
        expect(screen.getByRole("list").tagName).toBe("UL");
    });
});

describe("Tabs", () => {
    it("brings the current tab into sight when the row is wider than the screen", () => {
        const offset = vi.spyOn(HTMLElement.prototype, "offsetLeft", "get").mockReturnValue(600);
        const own = vi.spyOn(HTMLElement.prototype, "offsetWidth", "get").mockReturnValue(100);
        const room = vi.spyOn(HTMLElement.prototype, "clientWidth", "get").mockReturnValue(300);
        renderPage(
            <Tabs label="Розділи">
                <Tab to="?scope=first" active={false}>
                    Перший
                </Tab>
                <Tab to="?scope=last" active>
                    Останній
                </Tab>
            </Tabs>,
            { path: "/list" },
        );

        expect(screen.getByRole("navigation", { name: "Розділи" }).scrollLeft).toBe(500);
        [offset, own, room].forEach((spy) => spy.mockRestore());
    });
});

describe("DataGrid", () => {
    /** A row of the test table. */
    interface Row {
        /** The id. */
        readonly id: string;
        /** The title. */
        readonly title: string;
        /** The number of pages. */
        readonly pages?: number;
    }

    /** The columns of a table the server pages. */
    const columns: GridColumn<Row>[] = [
        { key: "title", title: "Назва", sortKey: "title", primary: true, render: (row) => row.title },
        { key: "id", title: "Код", sortKey: "code", render: (row) => row.id },
        { key: "actions", title: "Дії", actions: true, render: () => <button type="button">Видалити</button> },
    ];

    /** The columns of a table that got its list whole. */
    const listColumns: ListColumn<Row>[] = [
        { key: "title", title: "Назва", sortValue: (row) => row.title, primary: true, render: (row) => row.title },
        { key: "pages", title: "Сторінок", sortValue: (row) => row.pages, end: true, render: (row) => row.pages ?? "—" },
        { key: "note", title: "Примітка", unsorted: "The same text in every row.", render: () => "без приміток" },
    ];

    /** The columns of a table whose rows open their document. */
    const linkedColumns: GridColumn<Row>[] = [
        {
            key: "title",
            title: "Назва",
            sortKey: "title",
            primary: true,
            render: (row) => <GridPrimary to={`/documents/${row.id}`}>{row.title}</GridPrimary>,
        },
        { key: "id", title: "Код", sortKey: "code", render: (row) => `код ${row.id}` },
        { key: "actions", title: "Дії", actions: true, render: () => <button type="button">Видалити</button> },
    ];

    /** One row that opens its document. */
    const linked = { items: [{ id: "a", title: "Акт" }], page: 1, pageSize: 10, totalCount: 1 };

    afterEach(() => forgetColumnWidths());

    /** Twenty-three rows: «Документ 1» … «Документ 23», with as many pages as their number. */
    const list: Row[] = Array.from({ length: 23 }, (_, index) => ({
        id: String(index + 1),
        title: `Документ ${index + 1}`,
        pages: index + 1,
    }));

    /**
     * The titles of the rows on the screen, in their order.
     * @returns The first cell of every row.
     */
    function shownTitles(): string[] {
        return screen
            .getAllByRole("row")
            .slice(1)
            .map((row) => within(row).getAllByRole("cell")[0]?.textContent ?? "");
    }

    it("shows the rows and asks the server for another order, ascending first and then descending", async () => {
        const { router, user } = renderPage(
            <DataGrid
                columns={columns}
                result={{ items: [{ id: "a", title: "Акт" }], page: 1, pageSize: 10, totalCount: 1 }}
                rowKey={(row) => row.id}
                caption="Документи"
                emptyIcon={FileText}
                emptyTitle="Порожньо"
            />,
            { path: "/list", state: { view: "page=3" } },
        );

        expect(within(screen.getByRole("table", { name: "Документи" })).getByText("Акт")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: /Назва/ }));
        expect(router.state.location.state).toMatchObject({ view: "sortBy=title&descending=false" });
        expect(screen.getByRole("columnheader", { name: /Назва/ })).toHaveAttribute("aria-sort", "ascending");
        await user.click(screen.getByRole("button", { name: /Назва/ }));
        expect(router.state.location.state).toMatchObject({ view: "sortBy=title&descending=true" });
        expect(screen.getByRole("columnheader", { name: /Назва/ })).toHaveAttribute("aria-sort", "descending");
        expect(screen.getByRole("columnheader", { name: /Код/ })).not.toHaveAttribute("aria-sort");

        await user.click(screen.getByRole("button", { name: /Код/ }));
        expect(router.state.location.state).toMatchObject({ view: "sortBy=code&descending=false" });
    });

    it("has a heading that sorts for every column but the one of the buttons", () => {
        renderPage(
            <DataGrid
                columns={columns}
                result={{ items: [{ id: "a", title: "Акт" }], page: 1, pageSize: 10, totalCount: 1 }}
                rowKey={(row) => row.id}
                caption="Документи"
                emptyIcon={FileText}
                emptyTitle="Порожньо"
            />,
            { path: "/list" },
        );

        const headings = screen.getAllByRole("columnheader");
        expect(headings).toHaveLength(3);
        expect(within(headings[0] as HTMLElement).getByRole("button", { name: /Назва/ })).toBeInTheDocument();
        expect(within(headings[1] as HTMLElement).getByRole("button", { name: /Код/ })).toBeInTheDocument();
        expect(within(headings[2] as HTMLElement).queryByRole("button")).not.toBeInTheDocument();
        expect(headings[2]).toHaveTextContent("Дії");
    });

    it("stays a table with headings whatever its room, and has no «Сортувати» list", () => {
        renderPage(
            <DataGrid
                columns={listColumns}
                rows={list}
                rowKey={(row) => row.id}
                caption="Документи"
                emptyIcon={FileText}
                emptyTitle="Порожньо"
            />,
            { path: "/list" },
        );

        expect(screen.getByRole("table", { name: "Документи" })).toBeInTheDocument();
        expect(screen.getAllByRole("columnheader")).toHaveLength(3);
        expect(screen.queryByRole("combobox", { name: "Сортувати" })).not.toBeInTheDocument();
        expect(screen.getAllByRole("cell")[0]).not.toHaveAttribute("data-label");
    });

    it("pages a list that came whole: ten rows, then the next ten", async () => {
        const { user } = renderPage(
            <DataGrid
                columns={listColumns}
                rows={list}
                rowKey={(row) => row.id}
                caption="Документи"
                emptyIcon={FileText}
                emptyTitle="Порожньо"
            />,
            { path: "/list" },
        );

        expect(shownTitles()).toEqual(list.slice(0, 10).map((row) => row.title));
        expect(screen.getByText("1–10 з 23")).toBeInTheDocument();
        await user.click(screen.getByRole("link", { name: "Наступна сторінка" }));
        expect(shownTitles()).toEqual(list.slice(10, 20).map((row) => row.title));
        await user.click(screen.getByRole("link", { name: "3" }));
        expect(shownTitles()).toEqual(["Документ 21", "Документ 22", "Документ 23"]);
    });

    it("sorts a list that came whole by the value of the column and returns to the first page", async () => {
        const { router, user } = renderPage(
            <DataGrid
                columns={listColumns}
                rows={list}
                rowKey={(row) => row.id}
                caption="Документи"
                emptyIcon={FileText}
                emptyTitle="Порожньо"
            />,
            { path: "/list", state: { view: "page=2" } },
        );

        await user.click(screen.getByRole("button", { name: /Сторінок/ }));
        expect(router.state.location.state).toMatchObject({ view: "sortBy=pages&descending=false" });
        expect(shownTitles().slice(0, 3)).toEqual(["Документ 1", "Документ 2", "Документ 3"]);
        await user.click(screen.getByRole("button", { name: /Сторінок/ }));
        expect(shownTitles().slice(0, 3)).toEqual(["Документ 23", "Документ 22", "Документ 21"]);
        expect(screen.getByRole("columnheader", { name: /Сторінок/ })).toHaveAttribute("aria-sort", "descending");

        // The digits of a title are read as a number: «Документ 9» stands before «Документ 10».
        await user.click(screen.getByRole("button", { name: /Назва/ }));
        expect(shownTitles()).toEqual(list.slice(0, 10).map((row) => row.title));
        expect(screen.queryByRole("button", { name: /Примітка/ })).not.toBeInTheDocument();
    });

    it("keeps the order and the page of a second grid apart from the first", async () => {
        const { router, user } = renderPage(
            <>
                <DataGrid
                    columns={listColumns}
                    rows={list}
                    rowKey={(row) => row.id}
                    caption="Перші"
                    emptyIcon={FileText}
                    emptyTitle="Порожньо"
                />
                <DataGrid
                    columns={listColumns}
                    rows={list}
                    rowKey={(row) => row.id}
                    caption="Другі"
                    emptyIcon={FileText}
                    emptyTitle="Порожньо"
                    pageParam="second"
                />
            </>,
            { path: "/list", state: { view: "page=2" } },
        );

        const second = screen.getByRole("table", { name: "Другі" });
        await user.click(within(second).getByRole("button", { name: /Сторінок/ }));
        await user.click(within(second).getByRole("button", { name: /Сторінок/ }));
        expect(router.state.location.state).toMatchObject({ view: "page=2&secondSortBy=pages&secondDescending=true" });
        expect(within(second).getAllByRole("row")[1]).toHaveTextContent("Документ 23");
        // The first grid is still on its second page, in the order the list came in.
        expect(within(screen.getByRole("table", { name: "Перші" })).getAllByRole("row")[1]).toHaveTextContent("Документ 11");
    });

    it("keeps its view to itself in a dialog: two arrows, nothing in the history", async () => {
        /**
         * A grid whose view is the component's own.
         * @returns The grid.
         */
        function Local() {
            const grid = useGridState();
            return (
                <DataGrid
                    columns={listColumns}
                    rows={list}
                    rowKey={(row) => row.id}
                    caption="Документи"
                    emptyIcon={FileText}
                    emptyTitle="Порожньо"
                    state={grid}
                />
            );
        }

        const { router, user } = renderPage(<Local />, { path: "/list" });

        expect(shownTitles()).toHaveLength(10);
        await user.click(screen.getByRole("button", { name: "Наступна сторінка" }));
        expect(shownTitles()[0]).toBe("Документ 11");
        await user.click(screen.getByRole("button", { name: /Сторінок/ }));
        await user.click(screen.getByRole("button", { name: /Сторінок/ }));
        expect(shownTitles()[0]).toBe("Документ 23");
        expect(screen.getByText("1–10 з 23")).toBeInTheDocument();
        expect(router.state.location.state).toBeNull();
        expect(screen.queryByRole("link", { name: "Наступна сторінка" })).not.toBeInTheDocument();
    });

    it("lets the keyboard reach a table that does not fit, as a region named by its caption", () => {
        const scrollWidth = vi.spyOn(HTMLElement.prototype, "scrollWidth", "get").mockReturnValue(900);
        const clientWidth = vi.spyOn(HTMLElement.prototype, "clientWidth", "get").mockReturnValue(300);
        renderPage(
            <DataGrid
                columns={listColumns}
                rows={list}
                rowKey={(row) => row.id}
                caption="Документи"
                emptyIcon={FileText}
                emptyTitle="Порожньо"
            />,
            { path: "/list" },
        );

        const region = screen.getByRole("region", { name: "Документи" });
        expect(region).toHaveAttribute("tabindex", "0");
        expect(region.parentElement).toHaveAttribute("data-more-after");
        expect(within(region).getByRole("table", { name: "Документи" })).toBeInTheDocument();
        [scrollWidth, clientWidth].forEach((spy) => spy.mockRestore());
    });

    it("is no stop of the Tab key while the table fits", () => {
        renderPage(
            <DataGrid
                columns={listColumns}
                rows={list}
                rowKey={(row) => row.id}
                caption="Документи"
                emptyIcon={FileText}
                emptyTitle="Порожньо"
            />,
            { path: "/list" },
        );

        expect(screen.queryByRole("region", { name: "Документи" })).not.toBeInTheDocument();
        expect(screen.getByRole("table", { name: "Документи" }).parentElement).not.toHaveAttribute("tabindex");
    });

    it("gives every column but the one of the buttons a handle that resizes it", () => {
        renderPage(
            <DataGrid
                columns={columns}
                result={linked}
                rowKey={(row) => row.id}
                caption="Документи"
                emptyIcon={FileText}
                emptyTitle="Порожньо"
            />,
            { path: "/list" },
        );

        const handles = screen.getAllByRole("separator");
        expect(handles.map((handle) => handle.getAttribute("aria-label"))).toEqual(["Ширина стовпця: Назва", "Ширина стовпця: Код"]);
        handles.forEach((handle) => {
            expect(handle).toHaveAttribute("aria-orientation", "vertical");
            expect(handle).toHaveAttribute("tabindex", "0");
            expect(handle).toHaveAttribute("aria-valuemin", "88");
            // A separator that takes the focus always has a value (nothing is laid out here, so it is 0).
            expect(handle).toHaveAttribute("aria-valuenow", "0");
        });
        // Nobody resized anything: the browser lays the table out by its content.
        expect(screen.getByRole("table", { name: "Документи" })).not.toHaveAttribute("data-sized");
    });

    it("resizes a column from the keyboard: the arrows by a step, Home to the narrowest", async () => {
        const { router, user } = renderPage(
            <DataGrid
                columns={columns}
                result={linked}
                rowKey={(row) => row.id}
                caption="Документи"
                emptyIcon={FileText}
                emptyTitle="Порожньо"
            />,
            { path: "/list" },
        );

        // Nothing is laid out here, so every column starts at the narrowest width: 5.5rem, 88 px.
        const handle = screen.getByRole("separator", { name: "Ширина стовпця: Код" });
        handle.focus();
        expect(handle).toHaveAttribute("aria-valuenow", "0");
        await user.keyboard("{ArrowRight}{ArrowRight}");
        expect(handle).toHaveAttribute("aria-valuenow", "120");
        expect(screen.getByRole("table", { name: "Документи" })).toHaveAttribute("data-sized");
        expect(screen.getByRole("separator", { name: "Ширина стовпця: Назва" })).toHaveAttribute("aria-valuenow", "88");
        await user.keyboard("{ArrowLeft}");
        expect(handle).toHaveAttribute("aria-valuenow", "104");
        await user.keyboard("{Home}");
        expect(handle).toHaveAttribute("aria-valuenow", "88");
        // Never narrower than the narrowest.
        await user.keyboard("{ArrowLeft}");
        expect(handle).toHaveAttribute("aria-valuenow", "88");
        // The handle sorts nothing.
        expect(router.state.location.state).toBeNull();
    });

    it("resizes a column by dragging its handle, and a press on the handle never sorts", () => {
        const { router } = renderPage(
            <DataGrid
                columns={columns}
                result={linked}
                rowKey={(row) => row.id}
                caption="Документи"
                emptyIcon={FileText}
                emptyTitle="Порожньо"
            />,
            { path: "/list" },
        );

        const handle = screen.getByRole("separator", { name: "Ширина стовпця: Назва" });
        fireEvent.pointerDown(handle, { pointerId: 7, pointerType: "mouse", button: 0, clientX: 100 });
        fireEvent.pointerMove(handle, { pointerId: 7, clientX: 148 });
        // 48 px are 3rem: 5.5rem + 3rem = 8.5rem, 136 px.
        expect(handle).toHaveAttribute("aria-valuenow", "136");
        // Another pointer moves nothing.
        fireEvent.pointerMove(handle, { pointerId: 9, clientX: 400 });
        expect(handle).toHaveAttribute("aria-valuenow", "136");
        fireEvent.pointerUp(handle, { pointerId: 7, clientX: 148 });
        fireEvent.pointerMove(handle, { pointerId: 7, clientX: 300 });
        expect(handle).toHaveAttribute("aria-valuenow", "136");
        fireEvent.click(handle);
        expect(router.state.location.state).toBeNull();

        const table = screen.getByRole("table", { name: "Документи" });
        const widths = [...table.querySelectorAll("col")].map((column) => column.style.width);
        // The last column names no width: it takes what the others leave.
        expect(widths).toEqual(["8.5rem", "5.5rem", ""]);
        expect(table).toHaveAttribute("data-sized");
    });

    it("fits a column to its content by a double click on its handle, and by Enter", async () => {
        const rectangle = vi
            .spyOn(HTMLElement.prototype, "getBoundingClientRect")
            .mockReturnValue({ width: 200, height: 40, top: 0, left: 0, right: 200, bottom: 40, x: 0, y: 0, toJSON: () => ({}) });
        const { user } = renderPage(
            <DataGrid
                columns={columns}
                result={linked}
                rowKey={(row) => row.id}
                caption="Документи"
                emptyIcon={FileText}
                emptyTitle="Порожньо"
            />,
            { path: "/list" },
        );

        const handle = screen.getByRole("separator", { name: "Ширина стовпця: Код" });
        await user.dblClick(handle);
        expect(handle).toHaveAttribute("aria-valuenow", "200");
        expect(screen.getByRole("table", { name: "Документи" })).not.toHaveAttribute("data-fitting");

        // A press on the handle leaves the focus where it was; the keyboard reaches the handle by Tab.
        handle.focus();
        await user.keyboard("{Home}");
        expect(handle).toHaveAttribute("aria-valuenow", "88");
        await user.keyboard("{Enter}");
        expect(handle).toHaveAttribute("aria-valuenow", "200");
        rectangle.mockRestore();
    });

    it("keeps the widths of a grid for the visit and gives another grid its own", async () => {
        const first = renderPage(
            <DataGrid
                columns={columns}
                result={linked}
                rowKey={(row) => row.id}
                caption="Документи"
                emptyIcon={FileText}
                emptyTitle="Порожньо"
            />,
            { path: "/list" },
        );
        screen.getByRole("separator", { name: "Ширина стовпця: Код" }).focus();
        await first.user.keyboard("{ArrowRight}");
        first.unmount();

        renderPage(
            <>
                <DataGrid
                    columns={columns}
                    result={linked}
                    rowKey={(row) => row.id}
                    caption="Документи"
                    emptyIcon={FileText}
                    emptyTitle="Порожньо"
                />
                <DataGrid
                    columns={columns}
                    result={linked}
                    rowKey={(row) => row.id}
                    caption="Інші"
                    emptyIcon={FileText}
                    emptyTitle="Порожньо"
                />
            </>,
            { path: "/list" },
        );

        expect(screen.getByRole("table", { name: "Документи" })).toHaveAttribute("data-sized");
        expect(screen.getByRole("table", { name: "Інші" })).not.toHaveAttribute("data-sized");
    });

    it("opens a row by a press anywhere in it, through the one link of its title", async () => {
        const { user } = renderPage(
            <DataGrid
                columns={linkedColumns}
                result={linked}
                rowKey={(row) => row.id}
                caption="Документи"
                emptyIcon={FileText}
                emptyTitle="Порожньо"
            />,
            { path: "/list" },
        );

        const row = screen.getAllByRole("row")[1] as HTMLElement;
        expect(within(row).getAllByRole("link")).toHaveLength(1);
        expect(within(row).getByRole("link", { name: "Акт" })).toHaveAttribute("href", "/documents/a");
        await user.click(within(row).getByText("код a"));
        expect(await navigatedTo()).toBe("/documents/a");
    });

    it("opens a row from the keyboard by Enter on its title", async () => {
        const { user } = renderPage(
            <DataGrid
                columns={linkedColumns}
                result={linked}
                rowKey={(row) => row.id}
                caption="Документи"
                emptyIcon={FileText}
                emptyTitle="Порожньо"
            />,
            { path: "/list" },
        );

        screen.getByRole("link", { name: "Акт" }).focus();
        await user.keyboard("{Enter}");
        expect(await navigatedTo()).toBe("/documents/a");
    });

    it("leaves a press on a button of the row to the button", async () => {
        const { router, user } = renderPage(
            <DataGrid
                columns={linkedColumns}
                result={linked}
                rowKey={(row) => row.id}
                caption="Документи"
                emptyIcon={FileText}
                emptyTitle="Порожньо"
            />,
            { path: "/list" },
        );

        await user.click(screen.getByRole("button", { name: "Видалити" }));
        expect(router.state.location.pathname).toBe("/list");
        expect(screen.getByRole("table", { name: "Документи" })).toBeInTheDocument();
    });

    it("opens a row in a new tab by Ctrl and by the wheel, and stays on the page", () => {
        const open = vi.spyOn(window, "open").mockReturnValue(null);
        const { router } = renderPage(
            <DataGrid
                columns={linkedColumns}
                result={linked}
                rowKey={(row) => row.id}
                caption="Документи"
                emptyIcon={FileText}
                emptyTitle="Порожньо"
            />,
            { path: "/list" },
        );

        const cell = screen.getByText("код a");
        fireEvent.click(cell, { ctrlKey: true });
        expect(open).toHaveBeenCalledTimes(1);
        expect(String(open.mock.calls[0]?.[0])).toMatch(/\/documents\/a$/);
        expect(open.mock.calls[0]?.slice(1)).toEqual(["_blank", "noopener"]);
        fireEvent(cell, new MouseEvent("auxclick", { bubbles: true, cancelable: true, button: 1 }));
        expect(open).toHaveBeenCalledTimes(2);
        // The other button opens nothing.
        fireEvent(cell, new MouseEvent("auxclick", { bubbles: true, cancelable: true, button: 2 }));
        expect(open).toHaveBeenCalledTimes(2);
        expect(router.state.location.pathname).toBe("/list");
        open.mockRestore();
    });

    it("does not leave the page for a press that selected a text of the row", async () => {
        const { router } = renderPage(
            <DataGrid
                columns={linkedColumns}
                result={linked}
                rowKey={(row) => row.id}
                caption="Документи"
                emptyIcon={FileText}
                emptyTitle="Порожньо"
            />,
            { path: "/list" },
        );

        const cell = screen.getByText("код a");
        const selection = vi
            .spyOn(document, "getSelection")
            .mockReturnValue({ isCollapsed: false, anchorNode: cell.firstChild, toString: () => "код" } as unknown as Selection);
        fireEvent.click(cell);
        selection.mockRestore();
        expect(router.state.location.pathname).toBe("/list");
        expect(screen.getByRole("table", { name: "Документи" })).toBeInTheDocument();
    });

    it("has nothing to press in a row that leads nowhere", async () => {
        const { router, user } = renderPage(
            <DataGrid
                columns={listColumns}
                rows={list}
                rowKey={(row) => row.id}
                caption="Документи"
                emptyIcon={FileText}
                emptyTitle="Порожньо"
            />,
            { path: "/list" },
        );

        const row = screen.getAllByRole("row")[1] as HTMLElement;
        expect(within(row).queryByRole("link")).not.toBeInTheDocument();
        await user.click(within(row).getByText("Документ 1"));
        expect(router.state.location.pathname).toBe("/list");
    });

    it("gives a text that is cut its whole self as the tooltip, and takes it back once the text fits", () => {
        renderPage(
            <DataGrid
                columns={linkedColumns}
                result={linked}
                rowKey={(row) => row.id}
                caption="Документи"
                emptyIcon={FileText}
                emptyTitle="Порожньо"
            />,
            { path: "/list" },
        );

        const text = screen.getByText("код a");
        text.style.textOverflow = "ellipsis";
        const scrollWidth = vi.spyOn(HTMLElement.prototype, "scrollWidth", "get").mockReturnValue(300);
        const clientWidth = vi.spyOn(HTMLElement.prototype, "clientWidth", "get").mockReturnValue(100);
        fireEvent.mouseOver(text);
        expect(text).toHaveAttribute("title", "код a");

        clientWidth.mockReturnValue(300);
        fireEvent.mouseOver(text);
        expect(text).not.toHaveAttribute("title");
        [scrollWidth, clientWidth].forEach((spy) => spy.mockRestore());
    });

    it("goes to the last page when the shown one is gone", async () => {
        const { router } = renderPage(
            <DataGrid
                columns={columns}
                result={{ items: [], page: 3, pageSize: 20, totalCount: 40 }}
                rowKey={(row) => row.id}
                caption="Документи"
                emptyIcon={FileText}
                emptyTitle="Порожньо"
            />,
            { path: "/list", state: { view: "search=a&page=3" } },
        );

        await waitFor(() => expect(router.state.location.state).toMatchObject({ view: "search=a&page=2" }));
    });

    it("shows the last page of a list that became shorter", () => {
        renderPage(
            <DataGrid
                columns={listColumns}
                rows={list}
                rowKey={(row) => row.id}
                caption="Документи"
                emptyIcon={FileText}
                emptyTitle="Порожньо"
            />,
            { path: "/list", state: { view: "page=9" } },
        );

        expect(shownTitles()).toEqual(["Документ 21", "Документ 22", "Документ 23"]);
    });

    it("says when there are no rows", () => {
        renderPage(
            <DataGrid
                columns={columns}
                result={{ items: [], page: 1, pageSize: 20, totalCount: 0 }}
                rowKey={(row) => row.id}
                caption="Документи"
                emptyIcon={FileText}
                emptyTitle="Документів не знайдено"
                emptyText="Змініть фільтри."
            />,
            { path: "/list" },
        );

        expect(screen.getByText("Документів не знайдено")).toBeInTheDocument();
        expect(screen.getByText("Змініть фільтри.")).toBeInTheDocument();
    });
});
