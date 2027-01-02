import { describe, expect, it } from "vitest";
import { describedCertificates, endsSoon, isBrowserAddress, isExpired, splitCertificates } from "./samlProvider";

/** A described certificate of the tests. */
const certificate = {
    content: "QUJD",
    subject: "CN=Provider",
    thumbprint: "AA11",
    notBefore: "2026-01-01T00:00:00Z",
    notAfter: "2027-01-01T00:00:00Z",
};

describe("splitCertificates", () => {
    it("reads PEM blocks and base64 texts, each once", () => {
        const pem = "-----BEGIN CERTIFICATE-----\nQUJD\nREVG\n-----END CERTIFICATE-----";
        expect(splitCertificates(`${pem}\n${pem}\n\nR0hJ\nSktM\n\nTU5P\n`)).toEqual(["QUJDREVG", "R0hJSktM", "TU5P"]);
        expect(splitCertificates(" \n\n ")).toEqual([]);
    });

    it("keeps the frame of anything else, so that the server refuses it", () => {
        expect(splitCertificates("-----BEGIN PRIVATE KEY-----\nQUJD\n-----END PRIVATE KEY-----")[0]).toContain("PRIVATE KEY");
    });
});

describe("describedCertificates", () => {
    it("finds what the server has described", () => {
        expect(describedCertificates("QU\nJD\n\nREVG", [certificate])).toEqual([certificate]);
    });
});

describe("endsSoon", () => {
    it("marks a certificate in its last thirty days and not one that ended", () => {
        expect(endsSoon(certificate, new Date("2026-12-01T23:59:59Z"))).toBe(false);
        expect(endsSoon(certificate, new Date("2026-12-02T00:00:01Z"))).toBe(true);
        expect(endsSoon(certificate, new Date("2026-12-31T23:59:59Z"))).toBe(true);
        expect(endsSoon(certificate, new Date("2027-01-01T00:00:00Z"))).toBe(false);
    });
});

describe("isExpired", () => {
    it("tells by the end of the certificate", () => {
        expect(isExpired(certificate, new Date("2026-12-31T23:59:59Z"))).toBe(false);
        expect(isExpired(certificate, new Date("2027-01-01T00:00:00Z"))).toBe(true);
    });
});

describe("isBrowserAddress", () => {
    it.each(["https://login.idp.example/saml2?tenant=1", "https://adfs/adfs/ls/"])("takes %s", (value) => {
        expect(isBrowserAddress(value)).toBe(true);
    });

    it.each(["", "http://login.idp.example", "javascript:alert(1)", "https://a@login.idp.example"])("refuses %s", (value) => {
        expect(isBrowserAddress(value)).toBe(false);
    });
});
