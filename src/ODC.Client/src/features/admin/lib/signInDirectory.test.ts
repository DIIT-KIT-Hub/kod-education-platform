import { describe, expect, it } from "vitest";
import { directoryAddress, hostChoices, readDirectoryAddress } from "./signInDirectory";

describe("directoryAddress", () => {
    it.each(["ldaps", "starttls"] as const)("is read back for %s", (tls) => {
        expect(readDirectoryAddress(directoryAddress("dc1.company.example", tls))).toEqual({ host: "dc1.company.example", tls });
    });

    it("names the scheme the server expects", () => {
        expect(directoryAddress("dc1.company.example", "ldaps")).toBe("ldaps://dc1.company.example");
        expect(directoryAddress("dc1.company.example", "starttls")).toBe("ldap://dc1.company.example");
    });
});

describe("hostChoices", () => {
    it("keeps a saved host the operator no longer allows", () => {
        expect(hostChoices(["a.example"], undefined)).toEqual(["a.example"]);
        expect(hostChoices(["A.example"], "a.example")).toEqual(["A.example"]);
        expect(hostChoices(["a.example"], "b.example")).toEqual(["a.example", "b.example"]);
    });
});
