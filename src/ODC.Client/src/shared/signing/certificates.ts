import { i18n } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { keyUsage, type KeyCertificate, type KeyOwner, type KeyType } from "./client";

/**
 * The name of a key type as Дія writes it: «ДСТУ 4145», «RSA», «ECDSA».
 * @param keyType The type, when known.
 * @returns The name, or null.
 */
export function keyTypeName(keyType: KeyType | null | undefined): string | null {
    switch (keyType) {
        case "DSTU4145":
            return i18n._(msg`ДСТУ 4145`);
        case "RSA":
            return "RSA";
        case "ECDSA":
            return "ECDSA";
        default:
            return null;
    }
}

/**
 * What a certificate's key is for, as Дія lists it after reading a key: «ЕЦП (ДСТУ 4145)» (digital signature),
 * «Неспростовність (ДСТУ 4145)» (non-repudiation: the certificate a qualified signature is made with) and «Протоколи
 * розподілу ключів (ДСТУ 4145)» (key agreement, for encryption).
 * @param usage The key usage bits of the certificate ({@link keyUsage}).
 * @param keyType The key type.
 * @returns The labels, in that order (empty for a usage none of them names).
 */
export function usageLabels(usage: number, keyType: KeyType | null | undefined): string[] {
    const type = keyTypeName(keyType);
    const suffix = type ? ` (${type})` : "";
    const labels: string[] = [];
    if (usage & keyUsage.digitalSignature) {
        labels.push(i18n._(msg`Цифровий підпис`) + suffix);
    }

    if (usage & keyUsage.nonRepudiation) {
        labels.push(i18n._(msg`Неспростовність`) + suffix);
    }

    if (usage & keyUsage.keyAgreement) {
        labels.push(i18n._(msg`Протоколи розподілу ключів`) + suffix);
    }

    return labels;
}

/**
 * The file name Дія gives a certificate it offers for download: `EU-<serial>.cer`.
 * @param certificate The certificate.
 * @returns The name.
 */
export function certificateFileName(certificate: Pick<KeyCertificate, "serial">): string {
    const serial = certificate.serial.replace(/[^0-9A-Za-z]/g, "");
    return `EU-${serial || "certificate"}.cer`;
}

/**
 * The certificate a key signs with for recipients in the EU: the first ECDSA or RSA one for signatures. A key without one
 * signs by the national algorithm alone, which European software does not read, and the server refuses such a signature.
 * @param owner The owner of the key read.
 * @returns The certificate, or null when the key has none.
 */
export function internationalCertificate(owner: KeyOwner): KeyCertificate | null {
    const suits = ({ keyType, usage }: KeyCertificate) =>
        (keyType === "ECDSA" || keyType === "RSA") && (usage & keyUsage.digitalSignature) !== 0;
    return owner.certificates?.find(suits) ?? null;
}

/**
 * Orders a key's certificates as Дія shows them: the signing ones (digital signature, non-repudiation) before the
 * key agreement ones, each group in the order the library listed them.
 * @param certificates The certificates.
 * @returns A new, ordered list.
 */
export function orderCertificates(certificates: readonly KeyCertificate[]): KeyCertificate[] {
    const signs = (certificate: KeyCertificate) =>
        (certificate.usage & (keyUsage.digitalSignature | keyUsage.nonRepudiation)) !== 0 ? 0 : 1;
    return certificates
        .map((certificate, index) => ({ certificate, index }))
        .sort((a, b) => signs(a.certificate) - signs(b.certificate) || a.index - b.index)
        .map((item) => item.certificate);
}
