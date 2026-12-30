import type { UserEvent } from "@testing-library/user-event";
import { screen, within } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it } from "vitest";
import { maxConditions } from "@/features/documents/lib/stageConditions";
import { makeTypeOption } from "@/features/documents/testing/helpers";
import type { StageConditionDto } from "@/shared/api/schema";
import { renderPage } from "@/test/render";
import { StageConditionsField, type ConditionChoices } from "./StageConditionsField";

/** What the conditions of the tests are made of. */
const choices: ConditionChoices = {
    fields: [
        { key: "$unit", label: "Підрозділ", kind: "Unit", options: [] },
        { key: "$type", label: "Вид", kind: "Type", options: [] },
        { key: "sum", label: "Сума", kind: "Number", options: [] },
        { key: "urgent", label: "Терміново", kind: "Flag", options: [] },
        { key: "fund", label: "Фонд", kind: "Choice", options: ["Загальний", "Спеціальний"] },
    ],
    units: [
        { id: "unit-1", name: "Канцелярія", code: "A-01", isOrganization: false, depth: 0 },
        { id: "unit-2", name: "Бухгалтерія", code: "A-02", isOrganization: false, depth: 0 },
    ],
    types: [makeTypeOption("t-1", "Наказ"), makeTypeOption("t-2", "Старий вид", { isActive: false })],
};

/**
 * Shows the conditions of a stage over a list that keeps what is chosen.
 * @param initial The conditions at first.
 * @param checked Whether the problems show.
 * @returns The page and a reading of the conditions.
 */
function show(initial: readonly StageConditionDto[] = [], checked = false) {
    let current = initial;

    /** The field with its list. */
    function Editor() {
        const [conditions, setConditions] = useState(initial);
        return (
            <StageConditionsField
                number={2}
                conditions={conditions}
                choices={choices}
                checked={checked}
                onChange={(next) => {
                    current = next;
                    setConditions(next);
                }}
            />
        );
    }

    return { ...renderPage(<Editor />), conditions: () => current };
}

/**
 * The names a choice offers, and one of them taken.
 * @param user The simulated user.
 * @param label The choice.
 * @param option The option to take.
 * @returns The names.
 */
async function choose(user: UserEvent, label: string, option: string): Promise<string[]> {
    const row = within(screen.getByRole("group", { name: "Умова 1" }));
    await user.click(row.getByRole("combobox", { name: label }));
    const options = await screen.findAllByRole("option");
    const names = options.map((item) => item.textContent ?? "");
    await user.click(screen.getByRole("option", { name: option }));
    return names;
}

describe("StageConditionsField", () => {
    it("compares a number", async () => {
        const { user, conditions } = show();
        await user.click(screen.getByRole("button", { name: "Додати умову до етапу 2" }));
        expect(screen.queryByRole("combobox", { name: "Порівняння" })).not.toBeInTheDocument();

        await choose(user, "Від чого залежить етап", "Сума");
        expect(await choose(user, "Порівняння", "не менше ніж")).toEqual([
            "більше ніж",
            "не менше ніж",
            "менше ніж",
            "дорівнює",
            "не дорівнює",
        ]);
        const number = screen.getByRole("textbox", { name: "Число" });
        await user.type(number, "1250,50");

        expect(conditions()).toEqual([{ field: "sum", label: "Сума", operator: "GreaterOrEqual", values: ["1250,50"], names: [] }]);
        await user.clear(number);
        expect(conditions()[0]?.values).toEqual([]);
    });

    it("asks a mark for nothing but whether it stands", async () => {
        const { user, conditions } = show([{ field: "", label: "", operator: "Equal", values: [], names: [] }]);

        await choose(user, "Від чого залежить етап", "Терміново");
        await choose(user, "Порівняння", "не позначено");

        expect(conditions()[0]).toMatchObject({ field: "urgent", operator: "IsFalse", values: [] });
        expect(screen.queryByRole("combobox", { name: "Значення" })).not.toBeInTheDocument();
    });

    it("lists several units with their names and keeps the first one when only one is compared", async () => {
        const { user, conditions } = show([{ field: "$unit", label: "Підрозділ", operator: "In", values: [], names: [] }]);

        await choose(user, "Додати значення", "Канцелярія");
        expect(await choose(user, "Додати значення", "Бухгалтерія")).toEqual(["Бухгалтерія"]);
        expect(conditions()[0]).toMatchObject({ values: ["unit-1", "unit-2"], names: ["Канцелярія", "Бухгалтерія"] });

        await user.click(screen.getByRole("button", { name: "Прибрати значення «Канцелярія»" }));
        expect(conditions()[0]).toMatchObject({ values: ["unit-2"], names: ["Бухгалтерія"] });
        await choose(user, "Додати значення", "Канцелярія");
        await choose(user, "Порівняння", "не дорівнює");

        expect(conditions()[0]).toMatchObject({ operator: "NotEqual", values: ["unit-2"], names: ["Бухгалтерія"] });
        expect(screen.queryByRole("list", { name: "Обрані значення" })).not.toBeInTheDocument();
    });

    it("offers no inactive type but keeps the one a condition already has, and a unit that is gone by its name", async () => {
        const type = show([{ field: "$type", label: "Вид", operator: "Equal", values: [], names: [] }]);
        expect(await choose(type.user, "Значення", "Наказ")).toEqual(["Наказ"]);
        type.unmount();

        const kept = show([{ field: "$type", label: "Вид", operator: "Equal", values: ["t-2"], names: ["Старий вид"] }]);
        expect(screen.getByRole("combobox", { name: "Значення" })).toHaveTextContent("Старий вид");
        kept.unmount();

        show([{ field: "$unit", label: "Підрозділ", operator: "Equal", values: ["unit-9"], names: ["Колишній відділ"] }]);
        expect(screen.getByRole("combobox", { name: "Значення" })).toHaveTextContent("Колишній відділ");
    });

    it("keeps the choice of an own field without a name beside it", async () => {
        const { user, conditions } = show([{ field: "fund", label: "Фонд", operator: "Equal", values: [], names: [] }]);

        await choose(user, "Значення", "Спеціальний");

        expect(conditions()[0]).toMatchObject({ values: ["Спеціальний"], names: [] });
    });

    it("says what is wrong at the part it is about", () => {
        show(
            [
                { field: "", label: "", operator: "Equal", values: [], names: [] },
                { field: "sum", label: "Сума", operator: "Equal", values: ["багато"], names: [] },
                { field: "fund", label: "Фонд", operator: "Equal", values: ["Закритий"], names: [] },
            ],
            true,
        );

        const row = (number: number) => within(screen.getByRole("group", { name: `Умова ${number}` }));
        expect(row(1).getByText("Оберіть, від чого залежить етап.")).toBeInTheDocument();
        expect(row(2).getByText("Вкажіть число, наприклад 1250,50.")).toBeInTheDocument();
        expect(row(3).getByText("Оберіть значення зі списку.")).toBeInTheDocument();
    });

    it("tells that all conditions must hold, takes no more than three and gives one up", async () => {
        const condition: StageConditionDto = { field: "urgent", label: "Терміново", operator: "IsTrue", values: [], names: [] };
        const { user, conditions } = show(Array.from({ length: maxConditions }, () => condition));
        expect(screen.getByText("Етап буде в маршруті, лише якщо документ відповідає всім умовам.")).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Додати умову до етапу 2" })).not.toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: "Прибрати умову 3" }));
        await user.click(screen.getByRole("button", { name: "Прибрати умову 2" }));

        expect(conditions()).toHaveLength(1);
        expect(screen.getByText("Етап буде в маршруті, лише якщо документ відповідає умові.")).toBeInTheDocument();
    });
});
