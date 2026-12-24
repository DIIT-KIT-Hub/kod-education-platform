import { describe, expect, it } from "vitest";
import { isIssuer, splitDomains } from "./signInProvider";

describe("splitDomains", () => {
    it("reads domains however they are separated, each once", () => {
        expect(splitDomains(" Company.ua\nfund.example, company.ua;\n\n")).toEqual(["company.ua", "fund.example"]);
        expect(splitDomains("  \n")).toEqual([]);
    });
});

describe("isIssuer", () => {
    it.each(["https://accounts.google.com", "https://sso.company.ua:8443/realms/main"])("takes %s", (value) => {
        expect(isIssuer(value)).toBe(true);
    });

    it.each([
        "",
        "accounts.google.com",
        "http://sso.company.ua",
        "https://keycloak",
        "https://sso.company.ua?tenant=1",
        "https://a@sso.company.ua",
    ])("refuses %s", (value) => {
        expect(isIssuer(value)).toBe(false);
    });
});
