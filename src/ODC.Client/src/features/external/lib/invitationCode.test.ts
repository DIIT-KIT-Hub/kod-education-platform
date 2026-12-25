import { describe, expect, it } from "vitest";
import { codeMaxLength, codeOfFragment } from "./invitationCode";

describe("codeOfFragment", () => {
    it.each([
        ["", ""],
        ["#", ""],
        ["#ORG-ABCDE-12345", "ORG-ABCDE-12345"],
        ["#ORG%2DABCDE%20", "ORG-ABCDE"],
        ["#ORG%", "ORG%"],
    ])("reads %j as %j", (hash, code) => {
        expect(codeOfFragment(hash)).toBe(code);
    });

    it("cuts what is longer than any code", () => {
        expect(codeOfFragment(`#${"A".repeat(500)}`)).toHaveLength(codeMaxLength);
    });
});
