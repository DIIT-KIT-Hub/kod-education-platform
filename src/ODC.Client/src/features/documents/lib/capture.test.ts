import { describe, expect, it } from "vitest";
import { makeCapture, makeCapturedValue, makeField } from "@/features/documents/testing/helpers";
import {
    amountText,
    captureReasonTexts,
    isRecognized,
    outcomeOf,
    ownFieldText,
    reasonTexts,
    typeOutcomeOf,
    valuesOf,
    within,
} from "./capture";

/** The types the form offers. */
const offered = new Set(["invoice", "act"]);

/**
 * A type the file looks like.
 * @param typeId The type.
 * @returns The suggestion.
 */
function suggestion(typeId: string) {
    return { typeId, name: typeId, level: "Check" as const, signs: [] };
}

describe("reasonTexts", () => {
    it("puts what asks for a closer look first and leaves the recognition out", () => {
        expect(reasonTexts(["NextToTotal", "Recognized", "DiffersFromWords"])).toEqual([
            captureReasonTexts.DiffersFromWords,
            captureReasonTexts.NextToTotal,
        ]);
    });
});

describe("outcomeOf", () => {
    const number = makeCapturedValue();

    it("offers the best value to an empty field", () => {
        const other = makeCapturedValue({ value: "7", display: "7" });

        expect(outcomeOf([number, other], { current: " " })).toEqual({ kind: "offer", offers: [{ value: number, text: "158/01-12" }] });
    });

    it("offers every value of those that fit equally", () => {
        const first = makeCapturedValue({ value: "1", reasons: ["SeveralFound"] });
        const second = makeCapturedValue({ value: "2", reasons: ["SeveralFound"] });

        expect(outcomeOf([first, second], { current: "" })).toMatchObject({ kind: "offer", offers: [{ text: "1" }, { text: "2" }] });
    });

    it("never offers to change a filled field: it only tells what differs", () => {
        expect(outcomeOf([number], { current: "159" })).toEqual({ kind: "note", value: number });
        expect(outcomeOf([number], { current: " 158/01-12 " })).toBeNull();
        expect(outcomeOf([], { current: "" })).toBeNull();
    });

    it("takes an amount written in another way for the same one", () => {
        const amount = makeCapturedValue({ field: "Amount", value: "12500.00" });

        expect(outcomeOf([amount], { current: "12 500", textOf: amountText })).toBeNull();
        expect(outcomeOf([amount], { current: "12500,01", textOf: amountText })).toMatchObject({ kind: "note" });
    });

    it("only tells a value the field has no room for", () => {
        expect(outcomeOf([number], { current: "", textOf: within(3) })).toEqual({ kind: "note", value: number });
    });
});

describe("typeOutcomeOf", () => {
    it("offers one type and two equal ones side by side", () => {
        expect(typeOutcomeOf([suggestion("invoice")], offered, "", false)).toMatchObject({ kind: "offer" });
        expect(typeOutcomeOf([suggestion("invoice"), suggestion("act")], offered, "", false)).toMatchObject({ kind: "tie" });
    });

    it("leaves a type the person chose alone", () => {
        expect(typeOutcomeOf([suggestion("invoice")], offered, "act", true)).toMatchObject({ kind: "note" });
        expect(typeOutcomeOf([suggestion("invoice")], offered, "invoice", true)).toBeNull();
    });

    it("offers no type the form does not have", () => {
        expect(typeOutcomeOf([suggestion("order")], offered, "", false)).toBeNull();
    });
});

describe("ownFieldText", () => {
    it("gives a field only what its kind takes", () => {
        const amount = makeCapturedValue({ field: "Amount", value: "12500.50" });
        const currency = makeCapturedValue({ field: "Currency", value: "UAH" });

        expect(ownFieldText(makeField({ kind: "Number" }), amount)).toBe("12500,50");
        expect(ownFieldText(makeField({ kind: "Choice", options: ["Долар США", "Гривня"] }), currency)).toBe("Гривня");
        expect(ownFieldText(makeField({ kind: "Choice", options: ["Злотий"] }), currency)).toBeNull();
        expect(ownFieldText(makeField({ kind: "Date" }), makeCapturedValue({ field: "Date", value: "вчора" }))).toBeNull();
    });
});

describe("a reading", () => {
    it("gives the values of one field and marks what came from a picture", () => {
        const number = makeCapturedValue();
        const capture = makeCapture({ values: [number, makeCapturedValue({ field: "Date", value: "2026-12-03" })] });

        expect(valuesOf(capture, "Number")).toEqual([number]);
        expect(valuesOf(null, "Number")).toEqual([]);
        expect(isRecognized(capture, number)).toBe(false);
        expect(isRecognized({ ...capture, source: "Recognized" }, number)).toBe(true);
    });
});
