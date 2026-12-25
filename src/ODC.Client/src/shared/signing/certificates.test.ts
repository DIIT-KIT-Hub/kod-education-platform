import { afterEach, describe, expect, it } from "vitest";
import { activateLocale } from "@/shared/i18n/i18n";
import { makeKeyOwner } from "@/test/signing";
import { certificateFileName, internationalCertificate, keyTypeName, orderCertificates, usageLabels } from "./certificates";
import { keyUsage, type KeyCertificate, type KeyType } from "./client";

/**
 * A certificate of a read key.
 * @param serial Its serial number.
 * @param usage Its key usage bits.
 * @param keyType Its key type.
 * @returns The certificate.
 */
function certificate(serial: string, usage: number, keyType: KeyType | null = "DSTU4145"): KeyCertificate {
    return { serial, usage, keyType, issuer: "КНЕДП ІДД ДПС", validFrom: null, validTo: null, data: new Uint8Array([0x30, 0x00]) };
}

afterEach(async () => {
    await activateLocale("uk");
});

describe("keyTypeName", () => {
    it("names every key type as Дія writes it", () => {
        expect(keyTypeName("DSTU4145")).toBe("ДСТУ 4145");
        expect(keyTypeName("RSA")).toBe("RSA");
        expect(keyTypeName("ECDSA")).toBe("ECDSA");
    });

    it("names nothing the library did not tell", () => {
        expect(keyTypeName(null)).toBeNull();
        expect(keyTypeName(undefined)).toBeNull();
        expect(keyTypeName("GOST" as KeyType)).toBeNull();
    });

    it("names the national type in English on an English page", async () => {
        await activateLocale("en");
        expect(keyTypeName("DSTU4145")).toBe("DSTU 4145");
        expect(keyTypeName("RSA")).toBe("RSA");
    });
});

describe("usageLabels", () => {
    it("names each usage with the key type, in Дія's order", () => {
        expect(usageLabels(keyUsage.digitalSignature, "DSTU4145")).toEqual(["Цифровий підпис (ДСТУ 4145)"]);
        expect(usageLabels(keyUsage.nonRepudiation, "DSTU4145")).toEqual(["Неспростовність (ДСТУ 4145)"]);
        expect(usageLabels(keyUsage.keyAgreement, "DSTU4145")).toEqual(["Протоколи розподілу ключів (ДСТУ 4145)"]);
        expect(usageLabels(keyUsage.keyAgreement | keyUsage.nonRepudiation | keyUsage.digitalSignature, "ECDSA")).toEqual([
            "Цифровий підпис (ECDSA)",
            "Неспростовність (ECDSA)",
            "Протоколи розподілу ключів (ECDSA)",
        ]);
        expect(usageLabels(keyUsage.digitalSignature | keyUsage.nonRepudiation, "RSA")).toEqual([
            "Цифровий підпис (RSA)",
            "Неспростовність (RSA)",
        ]);
    });

    it("leaves the key type out when it is unknown", () => {
        expect(usageLabels(keyUsage.digitalSignature | keyUsage.keyAgreement, null)).toEqual([
            "Цифровий підпис",
            "Протоколи розподілу ключів",
        ]);
        expect(usageLabels(keyUsage.nonRepudiation, undefined)).toEqual(["Неспростовність"]);
    });

    it("names no usage it does not know", () => {
        expect(usageLabels(0, "DSTU4145")).toEqual([]);
        // Key encipherment, data encipherment, certificate and CRL signing: none of them is shown.
        expect(usageLabels(0x04 | 0x08 | 0x20 | 0x40, "RSA")).toEqual([]);
        expect(usageLabels(0x04 | keyUsage.nonRepudiation, "RSA")).toEqual(["Неспростовність (RSA)"]);
    });

    it("speaks English on an English page", async () => {
        await activateLocale("en");
        expect(usageLabels(keyUsage.digitalSignature | keyUsage.nonRepudiation | keyUsage.keyAgreement, "DSTU4145")).toEqual([
            "Digital signature (DSTU 4145)",
            "Non-repudiation (DSTU 4145)",
            "Key agreement protocols (DSTU 4145)",
        ]);
    });
});

describe("certificateFileName", () => {
    it("names the file by the serial number", () => {
        expect(certificateFileName({ serial: "5E984D526F82F38F040000000E7E0B00" })).toBe("EU-5E984D526F82F38F040000000E7E0B00.cer");
        expect(certificateFileName({ serial: "0a1b" })).toBe("EU-0a1b.cer");
    });

    it("keeps only letters and digits of the serial, so the name is safe for any file system", () => {
        expect(certificateFileName({ serial: "5E:98:4D 52-6F" })).toBe("EU-5E984D526F.cer");
        expect(certificateFileName({ serial: "../../etc/passwd" })).toBe("EU-etcpasswd.cer");
        expect(certificateFileName({ serial: "Сертифікат 12" })).toBe("EU-12.cer");
    });

    it("falls back to a plain name for a serial with nothing usable", () => {
        expect(certificateFileName({ serial: "" })).toBe("EU-certificate.cer");
        expect(certificateFileName({ serial: ":: --" })).toBe("EU-certificate.cer");
        expect(certificateFileName({ serial: "ґ" })).toBe("EU-certificate.cer");
    });
});

describe("orderCertificates", () => {
    it("puts the signing certificates before the key agreement ones, each group in the library's order", () => {
        const agreementFirst = certificate("A1", keyUsage.keyAgreement);
        const signature = certificate("S1", keyUsage.digitalSignature);
        const agreementSecond = certificate("A2", keyUsage.keyAgreement);
        const nonRepudiation = certificate("S2", keyUsage.nonRepudiation | keyUsage.digitalSignature);
        const neither = certificate("N1", 0);
        const onlyNonRepudiation = certificate("S3", keyUsage.nonRepudiation);

        const input = [agreementFirst, signature, agreementSecond, neither, nonRepudiation, onlyNonRepudiation];
        const ordered = orderCertificates(input);

        expect(ordered.map((item) => item.serial)).toEqual(["S1", "S2", "S3", "A1", "A2", "N1"]);
        // A new list: the library's order is left as it was.
        expect(ordered).not.toBe(input);
        expect(input.map((item) => item.serial)).toEqual(["A1", "S1", "A2", "N1", "S2", "S3"]);
    });

    it("keeps a certificate that both signs and agrees on keys among the signing ones", () => {
        const both = certificate("B", keyUsage.keyAgreement | keyUsage.digitalSignature);
        const agreement = certificate("A", keyUsage.keyAgreement);
        expect(orderCertificates([agreement, both]).map((item) => item.serial)).toEqual(["B", "A"]);
    });

    it("gives an empty list for a key without certificates", () => {
        expect(orderCertificates([])).toEqual([]);
    });
});

describe("internationalCertificate", () => {
    it("finds the ECDSA or RSA certificate for signatures", () => {
        const national = certificate("D", keyUsage.digitalSignature);
        const agreement = certificate("A", keyUsage.keyAgreement, "ECDSA");
        const rsa = certificate("R", keyUsage.digitalSignature | keyUsage.nonRepudiation, "RSA");

        expect(internationalCertificate({ ...makeKeyOwner(), certificates: [national, agreement, rsa] })?.serial).toBe("R");
        expect(internationalCertificate({ ...makeKeyOwner(), certificates: [national, agreement] })).toBeNull();
        // A key whose certificates are unknown is not taken for a suitable one.
        expect(internationalCertificate(makeKeyOwner())).toBeNull();
    });
});
