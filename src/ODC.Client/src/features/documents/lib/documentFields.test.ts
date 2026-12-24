import { describe, expect, it } from "vitest";
import { makeField } from "@/features/documents/testing/helpers";
import { fieldProblem, fieldsAreRight, fieldsToSend } from "./documentFields";

const partner = makeField({ isRequired: true });
const sum = makeField({ key: "sum", label: "Сума", kind: "Number" });
const paid = makeField({ key: "paid", label: "Сплачено", kind: "Flag" });
const kind = makeField({ key: "kind", label: "Різновид", kind: "Choice", options: ["Разовий", "Рамковий"] });

describe("documentFields", () => {
    it("sends only the values of the type's own fields, a mark that is not set as such", () => {
        const values = { partner: " ТОВ ", sum: "", other: "зайве", kind: "Рамковий" };

        expect(fieldsToSend([partner, sum, paid, kind], values)).toEqual([
            { key: "partner", value: "ТОВ" },
            { key: "paid", value: "false" },
            { key: "kind", value: "Рамковий" },
        ]);
    });

    it("leaves out a choice the type does not offer any more", () => {
        expect(fieldsToSend([kind], { kind: "Старий" })).toEqual([]);
        expect(fieldProblem({ ...kind, isRequired: true }, { kind: "Старий" })).not.toBeNull();
    });

    it("asks for the required values, a required mark set", () => {
        expect(fieldsAreRight([partner], { partner: "  " })).toBe(false);
        expect(fieldsAreRight([partner], { partner: "ТОВ" })).toBe(true);
        expect(fieldsAreRight([{ ...paid, isRequired: true }], { paid: "false" })).toBe(false);
        expect(fieldsAreRight([{ ...paid, isRequired: true }], { paid: "true" })).toBe(true);
    });

    it.each(["1250", "1250,50", "-3.5", ",5", ""])("takes %j as a number", (value) => {
        expect(fieldProblem(sum, { sum: value })).toBeNull();
    });

    it.each(["тисяча", "1 250", "1,2,3", "1e5", "9".repeat(29)])("refuses %j as a number", (value) => {
        expect(fieldProblem(sum, { sum: value })).not.toBeNull();
    });
});
