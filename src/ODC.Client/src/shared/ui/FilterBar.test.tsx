import { screen, within } from "@testing-library/react";
import { useState } from "react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { renderPage } from "@/test/render";
import { DatePicker } from "./DatePicker";
import { Field } from "./Field";
import { FilterBar, FilterGroup, FilterRange, type AppliedFilter } from "./FilterBar";
import { SearchInput } from "./SearchInput";
import { Select } from "./Select";
import { TextInput } from "./TextInput";

/**
 * A list's toolbar with a search, a quick filter and two further ones.
 * @returns The toolbar.
 */
function Harness() {
    const [search, setSearch] = useState("");
    const [status, setStatus] = useState("");
    const [unit, setUnit] = useState("");
    const [from, setFrom] = useState("");
    const applied: AppliedFilter[] = [
        ...(unit ? [{ key: "unit", label: `Підрозділ: ${unit}`, onRemove: () => setUnit("") }] : []),
        ...(from ? [{ key: "from", label: `Створено від: ${from}`, onRemove: () => setFrom("") }] : []),
    ];

    return (
        <FilterBar
            search={<SearchInput compact value={search} onSearch={setSearch} placeholder="Назва або номер" />}
            quick={
                <Select
                    compact
                    aria-label="Статус"
                    value={status}
                    onChange={setStatus}
                    options={[
                        { value: "", label: "Усі статуси" },
                        { value: "Signed", label: "Підписані" },
                    ]}
                />
            }
            actions={<button type="button">Експорт</button>}
            applied={applied}
            filtered={search !== "" || status !== "" || applied.length > 0}
            found={7}
            onReset={() => {
                setSearch("");
                setStatus("");
                setUnit("");
                setFrom("");
            }}
        >
            <FilterGroup title="Дати">
                <FilterRange label="Створено">
                    <DatePicker aria-label="Створено від" value={from} onChange={setFrom} />
                    <DatePicker aria-label="Створено до" value="" onChange={() => undefined} />
                </FilterRange>
            </FilterGroup>
            <FilterGroup title="Люди й підрозділи">
                <Field label="Підрозділ">
                    {(ids) => <TextInput {...ids} value={unit} onChange={(event) => setUnit(event.target.value)} />}
                </Field>
            </FilterGroup>
        </FilterBar>
    );
}

describe("FilterBar", () => {
    afterEach(() => {
        vi.unstubAllGlobals();
    });

    it("keeps the further filters folded in named groups and counts the ones that are on", async () => {
        const page = renderPage(<Harness />);
        const bar = screen.getByRole("search", { name: "Пошук і фільтри" });
        const toggle = within(bar).getByRole("button", { name: "Фільтри" });

        expect(toggle).toHaveAttribute("aria-expanded", "false");
        expect(screen.queryByRole("group", { name: "Дати" })).not.toBeInTheDocument();
        // Nothing narrows the list yet: no result line, no reset.
        expect(screen.queryByText("Знайдено: 7")).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Скинути все" })).not.toBeInTheDocument();

        await page.user.click(toggle);
        expect(toggle).toHaveAttribute("aria-expanded", "true");
        expect(within(screen.getByRole("group", { name: "Дати" })).getByRole("group", { name: "Створено" })).toBeInTheDocument();
        expect(screen.getByRole("textbox", { name: "Створено від" })).toBeInTheDocument();
        // The words a narrow range shows before its two dates are for the eye: the fields carry their own names.
        const range = screen.getByRole("group", { name: "Створено" });
        expect(within(range).getByText("від")).toHaveAttribute("aria-hidden", "true");
        expect(within(range).getByText("до")).toHaveAttribute("aria-hidden", "true");

        await page.user.type(within(screen.getByRole("group", { name: "Люди й підрозділи" })).getByLabelText("Підрозділ"), "Кадри");
        expect(within(bar).getByRole("button", { name: "Фільтри (1)" })).toBeInTheDocument();
        expect(screen.getByRole("status")).toHaveTextContent("Знайдено: 7");
    });

    it("shows a chip for each further filter, which takes only that filter off, and resets them all at once", async () => {
        const page = renderPage(<Harness />);
        await page.user.click(screen.getByRole("button", { name: "Фільтри" }));
        await page.user.type(screen.getByLabelText("Підрозділ"), "Кадри");
        await page.user.type(screen.getByRole("textbox", { name: "Створено від" }), "01.12.2026{Enter}");

        const chips = within(screen.getByRole("list", { name: "Увімкнені фільтри" }));
        expect(chips.getAllByRole("listitem")).toHaveLength(2);
        await page.user.click(chips.getByRole("button", { name: "Прибрати фільтр: Підрозділ: Кадри" }));
        expect(screen.getByLabelText("Підрозділ")).toHaveValue("");
        expect(screen.getByRole("button", { name: "Фільтри (1)" })).toBeInTheDocument();

        await page.user.click(screen.getByRole("button", { name: "Скинути все" }));
        expect(screen.queryByRole("list", { name: "Увімкнені фільтри" })).not.toBeInTheDocument();
        expect(screen.getByRole("textbox", { name: "Створено від" })).toHaveValue("");
        expect(screen.getByRole("button", { name: "Фільтри" })).toBeInTheDocument();
    });

    it("tells the result and offers the reset when only the search or a quick filter narrows the list", async () => {
        const page = renderPage(<Harness />);
        await page.user.type(screen.getByRole("searchbox", { name: "Назва або номер" }), "наказ{Enter}");

        expect(await screen.findByRole("status")).toHaveTextContent("Знайдено: 7");
        // The search shows its own text: it gets no chip.
        expect(screen.queryByRole("list", { name: "Увімкнені фільтри" })).not.toBeInTheDocument();
        await page.user.click(screen.getByRole("button", { name: "Скинути все" }));
        expect(screen.getByRole("searchbox", { name: "Назва або номер" })).toHaveValue("");
    });

    it("opens the further filters as a sheet over the page on a phone, with the result on its button", async () => {
        vi.stubGlobal("matchMedia", (query: string) => ({
            matches: query.includes("max-width"),
            media: query,
            addEventListener: () => undefined,
            removeEventListener: () => undefined,
        }));
        const page = renderPage(<Harness />);
        const toggle = screen.getByRole("button", { name: "Фільтри" });
        expect(toggle).toHaveAttribute("aria-haspopup", "dialog");

        await page.user.click(toggle);
        const sheet = (await screen.findByRole("heading", { name: "Фільтри" })).closest("dialog") as HTMLElement;
        expect(within(sheet).getByRole("group", { name: "Дати" })).toBeInTheDocument();
        expect(within(sheet).getByRole("button", { name: "Скинути все" })).toBeDisabled();

        await page.user.type(within(sheet).getByLabelText("Підрозділ"), "Кадри");
        expect(within(sheet).getByRole("button", { name: "Скинути все" })).toBeEnabled();
        await page.user.click(within(sheet).getByRole("button", { name: "Показати (7)" }));
        expect(screen.getByRole("button", { name: "Фільтри (1)" })).toHaveAttribute("aria-expanded", "false");
    });

    it("needs no button of further filters when the list has none", () => {
        renderPage(<FilterBar search={<SearchInput compact value="" onSearch={() => undefined} placeholder="Назва" />} />);

        expect(screen.getByRole("searchbox", { name: "Назва" })).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Фільтри" })).not.toBeInTheDocument();
    });
});
