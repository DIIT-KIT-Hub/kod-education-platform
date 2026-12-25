import { describe, expect, it } from "vitest";
import { contractFormOf, contractProblems, contractRequest, contractValue, parseAmount } from "./contractTerms";
import { makeTerms } from "./testing";

describe("parseAmount", () => {
    it.each([
        ["12500", 12500],
        ["12 500,50", 12500.5],
        ["12\u00a0500.5", 12500.5],
        ["0", 0],
    ])("reads %s", (text, amount) => {
        expect(parseAmount(text)).toBe(amount);
    });

    it("tells no amount from a wrong one", () => {
        expect(parseAmount("  ")).toBeNull();
        expect(parseAmount("12,505")).toBeUndefined();
        expect(parseAmount("-5")).toBeUndefined();
        expect(parseAmount("1e5")).toBeUndefined();
        expect(parseAmount("12345678901234")).toBeUndefined();
    });
});

describe("contractProblems", () => {
    it("asks for the subject alone", () => {
        const empty = contractFormOf(null);

        expect(Object.keys(contractProblems(empty))).toEqual(["subject"]);
        expect(contractProblems({ ...empty, subject: "Оренда" })).toEqual({});
    });

    it("refuses an end before the start and a wrong currency of an amount", () => {
        const form = { ...contractFormOf(makeTerms()), startsOn: "2027-01-02", endsOn: "2027-01-01", currency: "гр" };

        expect(Object.keys(contractProblems(form)).sort()).toEqual(["currency", "endsOn"]);
        expect(contractProblems({ ...form, amount: "", endsOn: "2027-01-02" })).toEqual({});
    });

    it("asks for the end, the months and the notice of a contract that prolongs itself", () => {
        const form = { ...contractFormOf(makeTerms({ endsOn: null })), automatic: true, months: "121", noticeDays: "0" };

        expect(Object.keys(contractProblems(form)).sort()).toEqual(["endsOn", "months", "noticeDays"]);
    });
});

describe("contractRequest", () => {
    it("sends back what the card holds", () => {
        const terms = makeTerms({ prolongation: "Automatic", prolongationMonths: 6, noticeDays: 45 });

        expect(contractRequest(contractFormOf(terms), "2026-02-01T10:00:00Z", "d-9")).toEqual({
            subject: "Постачання паперу",
            prolongation: "Automatic",
            number: "15/П",
            signedOn: "2026-01-10",
            amount: 12500.5,
            currency: "UAH",
            includesVat: true,
            startsOn: "2026-01-15",
            endsOn: "2027-12-31",
            prolongationMonths: 6,
            noticeDays: 45,
            responsibleId: "u-2",
            unitId: "unit-1",
            notes: null,
            shownChangedAt: "2026-02-01T10:00:00Z",
            basisId: "d-9",
        });
    });

    it("leaves out what belongs to an amount or a prolongation there is none of", () => {
        const form = { ...contractFormOf(makeTerms()), amount: "" };

        expect(contractRequest(form, null, null)).toMatchObject({
            amount: null,
            currency: null,
            includesVat: false,
            prolongation: "None",
            prolongationMonths: null,
            noticeDays: null,
        });
    });
});

describe("contractValue", () => {
    /**
     * Shows the source text of a name.
     * @param name The name.
     * @returns Its text.
     */
    const translate = (name: { readonly message?: string }) => name.message ?? "";

    it("shows a recorded value as people read it", () => {
        expect(contractValue("EndsOn", "2027-12-31", translate)).toBe("31.12.2027");
        expect(contractValue("EndsOn", null, translate)).toBe("безстроково");
        expect(contractValue("Vat", "true", translate)).toBe("з ПДВ");
        expect(contractValue("Number", null, translate)).toBe("—");
        expect(contractValue("Subject", "Оренда", translate)).toBe("Оренда");
    });
});
