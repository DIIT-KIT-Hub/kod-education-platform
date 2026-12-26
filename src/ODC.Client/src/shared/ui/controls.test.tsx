import { I18nProvider } from "@lingui/react";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { FileText } from "lucide-react";
import { createContext, use, useState, type ReactNode } from "react";
import { createMemoryRouter, Link, RouterProvider } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import { i18n } from "@/shared/i18n/i18n";
import { renderPage } from "@/test/render";
import { DataGrid, type GridColumn } from "./DataGrid";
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
        const short = renderPage(<Pagination page={1} pageSize={20} totalCount={10} />, { path: "/list" });
        expect(screen.queryByRole("navigation", { name: "Сторінки" })).not.toBeInTheDocument();
        short.unmount();

        const fixed = renderPage(<Pagination page={1} pageSize={5} totalCount={5} pageSizes={null} />, { path: "/list" });
        expect(screen.queryByRole("navigation", { name: "Сторінки" })).not.toBeInTheDocument();
        fixed.unmount();

        // Eleven rows on a page of twenty: a smaller page is still a choice.
        renderPage(<Pagination page={1} pageSize={20} totalCount={11} />, { path: "/list" });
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
    }

    /** The columns of the test table. */
    const columns: GridColumn<Row>[] = [
        { key: "title", title: "Назва", sortKey: "title", primary: true, render: (row) => row.title },
        { key: "id", title: "Код", render: (row) => row.id },
    ];

    it("shows the rows and sorts by a column, ascending first and then descending", async () => {
        const { router, user } = renderPage(
            <DataGrid
                columns={columns}
                result={{ items: [{ id: "a", title: "Акт" }], page: 1, pageSize: 20, totalCount: 1 }}
                rowKey={(row) => row.id}
                caption="Документи"
                emptyIcon={FileText}
                emptyTitle="Порожньо"
            />,
            { path: "/list", state: { view: "page=3" } },
        );

        expect(within(screen.getByRole("table", { name: "Документи" })).getByText("Акт")).toBeInTheDocument();
        await user.click(screen.getByRole("link", { name: /Назва/ }));
        expect(router.state.location.state).toMatchObject({ view: "sortBy=title&descending=false" });
        await user.click(screen.getByRole("link", { name: /Назва/ }));
        expect(router.state.location.state).toMatchObject({ view: "sortBy=title&descending=true" });
        expect(screen.getByRole("columnheader", { name: /Назва/ })).toHaveAttribute("aria-sort", "descending");
        expect(screen.queryByRole("link", { name: /Код/ })).not.toBeInTheDocument();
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
