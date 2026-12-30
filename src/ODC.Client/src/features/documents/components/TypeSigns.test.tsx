import { screen, waitFor } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import type { SignDraft } from "@/features/documents/lib/typeSigns";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { chooseOption } from "@/test/signing";
import { TypeSigns } from "./TypeSigns";

/**
 * Shows the signs of a type as its form keeps them.
 * @param defaults The built-in signs.
 * @param checked Whether the form was sent once.
 * @returns The page and the changes.
 */
function show(defaults: Schemas["TypeSignDto"][], checked = false) {
    const onChange = vi.fn();

    /** The form that keeps the signs. */
    function Form() {
        const [signs, setSigns] = useState<readonly SignDraft[] | null>(null);
        return (
            <TypeSigns
                signs={signs}
                defaults={defaults}
                checked={checked}
                onChange={(next) => {
                    onChange(next);
                    setSigns(next);
                }}
            />
        );
    }

    return { ...renderPage(<Form />), onChange };
}

describe("TypeSigns", () => {
    it("builds signs for a type that has none, and takes them off again", async () => {
        const { user, onChange } = show([]);
        expect(screen.getByText(/Ознак немає/)).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Додати ознаку" }));
        await user.type(screen.getByRole("textbox", { name: /Слова в документі/ }), "НАКАЗУЮ");
        await chooseOption(user, "Де шукати", "Будь-де");
        await chooseOption(user, "Про що свідчить", "Сильно свідчить за цей вид");
        expect(onChange).toHaveBeenLastCalledWith([expect.objectContaining({ text: "НАКАЗУЮ", place: "Anywhere", weight: 3 })]);

        await user.click(screen.getByRole("button", { name: "Додати ознаку" }));
        const fields = screen.getAllByRole("textbox", { name: /Слова в документі/ });
        expect(fields).toHaveLength(2);
        await waitFor(() => expect(fields[1]).toHaveFocus());

        await user.click(screen.getByRole("button", { name: "Прибрати ознаку: НАКАЗУЮ" }));
        expect(screen.getByRole("status")).toHaveTextContent("Прибрано: НАКАЗУЮ");
        await user.click(screen.getByRole("button", { name: "Прибрати ознаку: Ознака 1" }));
        expect(screen.getByText(/Ознак немає/)).toBeInTheDocument();
        await waitFor(() => expect(screen.getByRole("button", { name: "Додати ознаку" })).toHaveFocus());
    });

    it("starts from the built-in signs and returns to them", async () => {
        const { user, onChange } = show([
            { text: "наказ", place: "Title", weight: 2 },
            { text: "акт", place: "Anywhere", weight: -5 },
        ]);
        expect(screen.getByRole("list", { name: "Вбудовані ознаки" })).toHaveTextContent("«наказ»У назві · Свідчить за цей вид");

        await user.click(screen.getByRole("button", { name: "Змінити ознаки" }));
        expect(screen.getAllByRole("textbox", { name: /Слова в документі/ })).toHaveLength(2);
        await user.click(screen.getByRole("button", { name: "Повернути вбудовані" }));

        expect(onChange).toHaveBeenLastCalledWith(null);
        expect(screen.getByText("Діють вбудовані ознаки.")).toBeInTheDocument();
    });

    it("says what is wrong once the form was sent", async () => {
        const { user } = show([{ text: "наказ", place: "Title", weight: 2 }], true);
        await user.click(screen.getByRole("button", { name: "Змінити ознаки" }));
        await user.click(screen.getByRole("button", { name: "Додати ознаку" }));
        expect(screen.getByText("Вкажіть слова або приберіть ознаку.")).toBeInTheDocument();

        await user.type(screen.getAllByRole("textbox", { name: /Слова в документі/ })[1] as HTMLElement, "Наказ");
        expect(screen.getAllByText("Така ознака вже є.")).toHaveLength(2);
    });
});
