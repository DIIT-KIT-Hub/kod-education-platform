import { screen, waitFor, within } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import { ApiError } from "@/shared/api/problem";
import { useEditedRecord, useTouched } from "@/shared/lib/editedRecord";
import { renderPage } from "@/test/render";
import { EditedRecord, readAgain, StaleRecord } from "./EditedRecord";

/** A record of the tests. */
interface Item {
    readonly revision: string;
    readonly name: string;
    readonly count: number;
}

/**
 * A form with one field, whose save the server always refuses as made from an earlier version.
 * @param props The record.
 * @returns The form.
 */
function Form({ item }: { readonly item: Item | null }) {
    const edited = useEditedRecord();
    const [name, setName] = useState(item?.name ?? "");
    useTouched(() => name !== (item?.name ?? ""));
    return (
        <>
            <StaleRecord title="Запис змінено" />
            <input aria-label="Назва" value={name} onChange={(event) => setName(event.target.value)} />
            <p>{`${item?.revision ?? "немає"}: ${item?.count ?? 0}`}</p>
            <button type="button" onClick={() => edited?.refused(new ApiError(409, "concurrency", "Дані змінилися."))}>
                Зберегти
            </button>
            <button type="button" onClick={() => edited?.saved<Item>((record) => record.name === "Друга")}>
                Збережено
            </button>
        </>
    );
}

/** The versions of the record that arrive one after another, as a query brings them. */
const arrivals: readonly Item[] = [
    { revision: "1", name: "Перша", count: 1 },
    { revision: "2", name: "Друга", count: 2 },
    { revision: "2", name: "Друга", count: 7 },
    { revision: "3", name: "Третя", count: 3 },
];

/**
 * A page that holds the record as its query would.
 * @param props What a reading answers.
 * @returns The page.
 */
function Page({ reload }: { readonly reload: () => Promise<Item | null> }) {
    const [arrived, setArrived] = useState(0);
    return (
        <>
            <button type="button" onClick={() => setArrived((count) => count + 1)}>
                Прочитати знову
            </button>
            <EditedRecord latest={arrivals[arrived] ?? null} reload={reload}>
                {(item) => <Form item={item} />}
            </EditedRecord>
        </>
    );
}

describe("EditedRecord", () => {
    it("gives an untouched form the newer version and leaves a touched one with its own", async () => {
        const { user } = renderPage(<Page reload={vi.fn()} />);
        const field = () => screen.getByRole("textbox", { name: "Назва" });
        const readAnew = () => user.click(screen.getByRole("button", { name: "Прочитати знову" }));

        await readAnew();
        expect(field()).toHaveValue("Друга");

        await user.type(field(), "!");
        // What the form does not hold is fresh while its version stands.
        await readAnew();
        expect(screen.getByText("2: 7")).toBeInTheDocument();
        await readAnew();
        expect(field()).toHaveValue("Друга!");
        expect(screen.getByText("2: 7")).toBeInTheDocument();
    });

    it("goes on from the version it saved itself, with what was typed meanwhile (R11-F03)", async () => {
        const { user } = renderPage(<Page reload={vi.fn()} />);
        const field = screen.getByRole("textbox", { name: "Назва" });
        await user.type(field, "!");
        await user.click(screen.getByRole("button", { name: "Збережено" }));
        await user.click(screen.getByRole("button", { name: "Прочитати знову" }));

        // The very same field, not a form begun anew.
        expect(screen.getByRole("textbox", { name: "Назва" })).toBe(field);
        expect(field).toHaveValue("Перша!");
        expect(screen.getByText("2: 2")).toBeInTheDocument();
    });

    it("offers what is saved now after a save made from an earlier version", async () => {
        const reload = vi.fn(() => Promise.resolve({ revision: "9", name: "Чинна", count: 9 }));
        const { user } = renderPage(<Page reload={reload} />);
        await user.type(screen.getByRole("textbox", { name: "Назва" }), "!");
        expect(screen.queryByText("Запис змінено")).not.toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: "Зберегти" }));
        expect(screen.getByText("Запис змінено")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Завантажити актуальну версію" }));
        await user.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Завантажити актуальну версію" }));

        await waitFor(() => expect(screen.getByRole("textbox", { name: "Назва" })).toHaveValue("Чинна"));
        expect(screen.queryByText("Запис змінено")).not.toBeInTheDocument();
    });

    it("reads nothing out of a failed reading", async () => {
        await expect(
            readAgain(
                () => Promise.resolve({ data: [1], isError: true }),
                ([one]) => one,
            ),
        ).resolves.toBeNull();
        await expect(
            readAgain(
                () => Promise.resolve({ data: [1, 2], isError: false }),
                (all) => all.find((n) => n > 1),
            ),
        ).resolves.toBe(2);
        await expect(
            readAgain(
                () => Promise.resolve({ data: [1], isError: false }),
                (all) => all.find((n) => n > 1),
            ),
        ).resolves.toBeNull();
    });
});
