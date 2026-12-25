import type { MessageDescriptor } from "@lingui/core";
import { describe, expect, it } from "vitest";
import type { UnitOptionDto } from "@/shared/api/schema";
import { i18n } from "@/shared/i18n/i18n";
import { makeCondition, makeField, makeTypeOption } from "@/features/documents/testing/helpers";
import {
    conditionFields,
    conditionProblem,
    describeCondition,
    describeConditions,
    describeSkip,
    emptyCondition,
    outlookOf,
    skippedOf,
    unitPathOf,
    type DocumentFacts,
} from "./stageConditions";

/** An own number, a choice, a flag and a text, which no condition asks of. */
const fields = [
    makeField({ key: "sum", label: "Сума", kind: "Number" }),
    makeField({ key: "source", label: "Джерело", kind: "Choice", options: ["Бюджет", "Грант"] }),
    makeField({ key: "urgent", label: "Терміново", kind: "Flag" }),
    makeField(),
];

/**
 * Reads a name in the language of the tests.
 * @param name The name.
 * @returns The text.
 */
const translate = (name: MessageDescriptor) => i18n._(name);

/**
 * A text with usual spaces between the digits.
 * @param text The text.
 * @returns The text.
 */
const plain = (text: string) => text.replace(/\s/gu, " ");

/**
 * What a document says.
 * @param values The values of its own fields.
 * @param changes What differs.
 * @returns The facts.
 */
function facts(values: Record<string, string> = {}, changes: Partial<DocumentFacts> = {}): DocumentFacts {
    return { typeId: "type-1", fields, values, unit: { ids: ["unit-2", "unit-1"], isWhole: true }, amount: null, ...changes };
}

/**
 * A unit of the tree.
 * @param id The identifier.
 * @param depth Its level.
 * @returns The unit.
 */
function unit(id: string, depth: number): UnitOptionDto {
    return { id, name: id, code: id, isOrganization: depth === 0, depth };
}

describe("outlookOf", () => {
    it.each([
        ["GreaterThan", "100000", "skipped"],
        ["GreaterThan", "100000,01", "included"],
        ["GreaterOrEqual", "100000", "included"],
        ["LessThan", "100000", "skipped"],
        ["LessThan", "-5", "included"],
        ["Equal", "100000.00", "included"],
        ["NotEqual", "100000", "skipped"],
        ["GreaterThan", "", "unknown"],
        ["GreaterThan", "багато", "unknown"],
    ] as const)("compares a number: %s with %s is %s", (operator, sum, outlook) => {
        expect(outlookOf([makeCondition({ operator })], facts({ sum }))).toBe(outlook);
    });

    it("compares a choice, a flag and the type", () => {
        const source = makeCondition({ field: "source", operator: "In", values: ["Грант", "Кредит"] });
        const urgent = makeCondition({ field: "urgent", operator: "IsTrue", values: [] });
        const type = makeCondition({ field: "$type", operator: "NotEqual", values: ["type-1"] });

        expect(outlookOf([source], facts({ source: "Грант" }))).toBe("included");
        expect(outlookOf([source], facts({ source: "Бюджет" }))).toBe("skipped");
        expect(outlookOf([source], facts())).toBe("unknown");
        // A flag nobody ticked is not set.
        expect(outlookOf([urgent], facts())).toBe("skipped");
        expect(outlookOf([{ ...urgent, operator: "IsFalse" }], facts())).toBe("included");
        expect(outlookOf([type], facts())).toBe("skipped");
        expect(outlookOf([type], facts({}, { typeId: "type-2" }))).toBe("included");
    });

    it("counts a unit with those above it, and tells nothing while they are not known", () => {
        const condition = makeCondition({ field: "$unit", operator: "Equal", values: ["unit-1"] });

        expect(outlookOf([condition], facts())).toBe("included");
        expect(outlookOf([condition], facts({}, { unit: { ids: ["unit-3"], isWhole: true } }))).toBe("skipped");
        expect(outlookOf([condition], facts({}, { unit: { ids: ["unit-3"], isWhole: false } }))).toBe("unknown");
        expect(outlookOf([{ ...condition, operator: "NotEqual" }], facts())).toBe("skipped");
    });

    it("keeps the stage while the amount of the contract is not known", () => {
        const condition = makeCondition({ field: "$amount", label: "" });

        expect(outlookOf([condition], facts())).toBe("included");
        expect(outlookOf([condition], facts({}, { amount: 80_000 }))).toBe("skipped");
        expect(outlookOf([condition], facts({}, { amount: 100_000.5 }))).toBe("included");
    });

    it("asks for every condition and leaves a field of another type to the server", () => {
        const urgent = makeCondition({ field: "urgent", operator: "IsTrue", values: [] });

        expect(outlookOf([makeCondition(), urgent], facts({ sum: "200000" }))).toBe("skipped");
        expect(outlookOf([makeCondition(), urgent], facts({ sum: "200000", urgent: "true" }))).toBe("included");
        expect(outlookOf([makeCondition({ field: "gone" })], facts())).toBe("unknown");
    });

    it("names the skipped stages by their numbers", () => {
        const person = { id: "a", fullName: "Коваль Ірина", email: "", position: null, photoId: null };
        const stages = [
            [{ person, role: "Sign" as const }],
            [{ person: { ...person, id: "b" }, role: "Approve" as const, conditions: [makeCondition()] }],
        ];

        expect(skippedOf(stages, facts({ sum: "1" })).map(({ number }) => number)).toEqual([2]);
        expect(skippedOf(stages, facts({ sum: "100001" }))).toEqual([]);
    });
});

describe("unitPathOf", () => {
    it("goes up the tree from the unit", () => {
        const units = [unit("org", 0), unit("a", 1), unit("a1", 2), unit("b", 1), unit("b1", 2)];

        expect(unitPathOf(units, "b1")).toEqual({ ids: ["b1", "b", "org"], isWhole: true });
        expect(unitPathOf(units, "org")).toEqual({ ids: ["org"], isWhole: true });
    });

    it("trusts only the unit itself when the head of the tree is not offered", () => {
        expect(unitPathOf([unit("a", 1), unit("b1", 2)], "b1")).toEqual({ ids: ["b1"], isWhole: false });
        expect(unitPathOf([unit("a", 1)], "")).toEqual({ ids: [], isWhole: false });
    });
});

describe("the words", () => {
    it("tell a condition", () => {
        expect(plain(describeCondition(makeCondition(), translate))).toBe("Сума > 100 000");
        expect(plain(describeCondition(makeCondition({ field: "$amount", operator: "Equal", values: ["2500.5"] }), translate))).toBe(
            "Сума договору = 2 500,5",
        );
        expect(
            describeCondition(
                makeCondition({ field: "$unit", operator: "In", values: ["1", "2"], names: ["Бухгалтерія", "Склад"] }),
                translate,
            ),
        ).toBe("Підрозділ — одне з: Бухгалтерія, Склад");
        // A choice may look like a number and stays as it was written.
        expect(describeCondition(makeCondition({ label: "Рік", operator: "Equal", values: ["2026"] }), translate)).toBe("Рік = 2026");
    });

    it("join several conditions", () => {
        const urgent = makeCondition({ label: "Терміново", operator: "IsTrue", values: [] });

        expect(plain(describeConditions([makeCondition(), urgent], translate))).toMatch(/^Сума > 100 000 (і|й|та) «Терміново» позначено$/u);
        expect(describeConditions([], translate)).toBe("");
    });

    it("tell why a stage was skipped with the opposite sign", () => {
        expect(plain(describeSkip({ condition: makeCondition(), seen: "80000" }, translate))).toBe("Сума 80 000 ≤ 100 000");
        expect(
            describeSkip(
                { condition: makeCondition({ field: "$type", operator: "Equal", values: ["1"], names: ["Договір"] }), seen: "Наказ" },
                translate,
            ),
        ).toBe("Вид документа Наказ ≠ Договір");
        expect(
            describeSkip({ condition: makeCondition({ label: "Терміново", operator: "IsTrue", values: [] }), seen: "false" }, translate),
        ).toBe("«Терміново» не позначено");
    });
});

describe("the conditions of a base route", () => {
    it("ask only of what can be compared, and of the amount of a contract", () => {
        const type = makeTypeOption("type-1", "Рахунок", { fields });

        expect(conditionFields(undefined).map(({ key }) => key)).toEqual(["$unit", "$type"]);
        expect(conditionFields(type).map(({ key }) => key)).toEqual(["$unit", "$type", "sum", "source", "urgent"]);
        expect(conditionFields({ ...type, isContract: true }).map(({ key }) => key)).toContain("$amount");
    });

    it("name the part that is wrong", () => {
        const offered = conditionFields(makeTypeOption("type-1", "Рахунок", { fields }));

        expect(conditionProblem(emptyCondition, offered)?.part).toBe("field");
        expect(conditionProblem(makeCondition({ field: "gone" }), offered)?.part).toBe("field");
        expect(conditionProblem(makeCondition({ values: [] }), offered)?.part).toBe("value");
        expect(conditionProblem(makeCondition({ values: ["сто"] }), offered)?.part).toBe("value");
        expect(conditionProblem(makeCondition({ field: "source", operator: "Equal", values: ["Кредит"] }), offered)?.part).toBe("value");
        expect(conditionProblem(makeCondition({ field: "urgent", operator: "IsTrue", values: [] }), offered)).toBeNull();
        expect(conditionProblem(makeCondition(), offered)).toBeNull();
    });
});
