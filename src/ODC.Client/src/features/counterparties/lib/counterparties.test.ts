import { describe, expect, it } from "vitest";
import { isEdrpou } from "@/shared/lib/edrpou";
import { codeProblem, contactProblems, contactsOf, emptyContact } from "./counterparties";

describe("counterparties", () => {
    it.each(["12345678", "34567896"])("takes the code %s with a right check digit", (code) => {
        expect(isEdrpou(code)).toBe(true);
    });

    it.each(["12345679", "1234567", "123456789", "1234567a", ""])("refuses the code «%s»", (code) => {
        expect(isEdrpou(code)).toBe(false);
    });

    it("asks a company and an entrepreneur for a code, but not a person", () => {
        expect(codeProblem("LegalEntity", " ")?.message).toBe("Вкажіть код ЄДРПОУ.");
        expect(codeProblem("Entrepreneur", "")?.message).toBe("Вкажіть РНОКПП підприємця.");
        expect(codeProblem("Individual", "")).toBeNull();
    });

    it("checks the digits by the kind", () => {
        expect(codeProblem("LegalEntity", "12345678")).toBeNull();
        expect(codeProblem("LegalEntity", "12345679")).not.toBeNull();
        expect(codeProblem("Entrepreneur", "1234567899")).toBeNull();
        expect(codeProblem("Individual", "1234567890")).not.toBeNull();
    });

    it("needs a name of a contact and a right address, if there is one", () => {
        expect(Object.keys(contactProblems(emptyContact()))).toEqual(["fullName"]);
        expect(Object.keys(contactProblems({ ...emptyContact(), fullName: "Ірина", email: "iryna" }))).toEqual(["email"]);
        expect(contactProblems({ ...emptyContact(), fullName: "Ірина", email: "iryna@example.com" })).toEqual({});
    });

    it("sends what was left empty as nothing", () => {
        expect(contactsOf([{ ...emptyContact(), fullName: " Ірина " }])).toEqual([
            { fullName: "Ірина", position: null, email: null, phone: null, note: null },
        ]);
    });
});
