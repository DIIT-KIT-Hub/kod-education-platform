import { describe, expect, it } from "vitest";
import { makeField } from "@/features/documents/testing/helpers";
import { definitionsOf, draftsOf, keyOf, moveField, numberOf, problemsOf, templateProblem, type FieldDraft } from "./documentTypes";

/** What the examples are made for. */
const example = { code: "CONTRACT", unit: "HR", day: "2026-12-25" };

/**
 * A field that is not saved yet.
 * @param id The identifier of the row.
 * @param label The name.
 * @param changes What differs.
 * @returns The draft.
 */
function draft(id: string, label: string, changes: Partial<FieldDraft> = {}): FieldDraft {
    return { id, key: null, label, kind: "Text", isRequired: false, maxLength: "", options: "", ...changes };
}

describe("numberOf", () => {
    it("puts the parts of the number in place of their marks", () => {
        expect(numberOf("{code}-{unit}/{yy}.{mm}-{n}", example)).toBe("CONTRACT-HR/26.12-000001");
        expect(numberOf("{yyyy}/{n}", example, "000042")).toBe("2026/000042");
    });
});

describe("templateProblem", () => {
    it.each(["{yyyy}/{n}", "Д-{n}", "", "{code}/{yy}/{n}"])("accepts %j", (template) => {
        expect(templateProblem(template, false, example)).toBeNull();
    });

    it.each(["{yyyy}", "{n}{n}", "{day}/{n}", "{n", "{N}/{n}"])("refuses %j", (template) => {
        expect(templateProblem(template, false, example)).not.toBeNull();
    });

    it("asks for the year when the type counts its own numbers", () => {
        expect(templateProblem("Д-{n}", true, example)).not.toBeNull();
        expect(templateProblem("Д-{yy}-{n}", true, example)).toBeNull();
    });

    it("refuses a number that would not fit", () => {
        expect(templateProblem(`${"Д".repeat(30)}{n}`, false, example)).not.toBeNull();
    });
});

describe("fields of a type", () => {
    it("moves a field and leaves the ends alone", () => {
        const fields = [draft("1", "А"), draft("2", "Б"), draft("3", "В")];
        expect(moveField(fields, 0, 1).map(({ id }) => id)).toEqual(["2", "1", "3"]);
        expect(moveField(fields, 0, -1)).toBe(fields);
    });

    it("says what is wrong with a field", () => {
        const same = [draft("1", "Сума"), draft("2", " сума ")];
        expect(problemsOf(draft("1", " "), [])).toHaveProperty("label");
        expect(problemsOf(same[0] as FieldDraft, same)).toHaveProperty("label");
        expect(problemsOf(draft("1", "Опис", { maxLength: "501" }), [])).toHaveProperty("maxLength");
        expect(problemsOf(draft("1", "Різновид", { kind: "Choice" }), [])).toHaveProperty("options");
        expect(problemsOf(draft("1", "Різновид", { kind: "Choice", options: "Так\nтак" }), [])).toHaveProperty("options");
        expect(problemsOf(draft("1", "Різновид", { kind: "Choice", options: "Так\nНі" }), [])).toEqual({});
    });

    it("makes a key of its own for every new field", () => {
        expect(keyOf("Сума договору", new Set())).toBe("suma_dohovoru");
        expect(keyOf("Сума", new Set(["suma"]))).toBe("suma_2");
        expect(keyOf("№ 1", new Set())).toBe("field");
    });

    it("keeps the keys of saved fields and sends only what their kind has", () => {
        const saved = draftsOf([makeField({ key: "suma", label: "Перейменовано", kind: "Number" })]);
        const sent = definitionsOf([
            ...saved,
            draft("n", "Сума", { kind: "Choice", options: "А\n\n Б ", maxLength: "5" }),
            draft("m", "Опис", { maxLength: "50" }),
        ]);

        expect(sent).toEqual([
            { key: "suma", label: "Перейменовано", kind: "Number", isRequired: false, maxLength: null, options: [] },
            { key: "suma_2", label: "Сума", kind: "Choice", isRequired: false, maxLength: null, options: ["А", "Б"] },
            { key: "opys", label: "Опис", kind: "Text", isRequired: false, maxLength: 50, options: [] },
        ]);
    });
});
