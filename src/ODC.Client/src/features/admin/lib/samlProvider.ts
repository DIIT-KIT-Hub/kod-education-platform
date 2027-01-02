import type { SamlCertificateDto } from "@/shared/api/schema";

/** The most signing certificates of a provider (matches SamlSettings.MaxCertificates). */
export const maxCertificates = 4;

/** One certificate in PEM, whatever its label is: a wrong one goes to the server, which says what is wrong. */
const pemBlock = /-----BEGIN [^-]+-----[\s\S]*?-----END [^-]+-----/gu;

/**
 * The certificates typed into the form: PEM blocks, or base64 texts with an empty line between them; a repeated one counts
 * once. The server judges each.
 * @param text The typed text.
 * @returns The certificates, each on one line without the PEM frame of a certificate.
 */
export function splitCertificates(text: string): string[] {
    const blocks = text.match(pemBlock) ?? [];
    const rest = text.replace(pemBlock, "\n\n").split(/\n\s*\n/u);
    return [...new Set([...blocks, ...rest].map(withoutFrame))].filter((certificate) => certificate !== "");
}

/**
 * Takes the PEM frame and the line breaks off a certificate. A frame of anything else, a private key above all, stays, so the
 * server refuses it.
 * @param text The certificate.
 * @returns The text on one line.
 */
function withoutFrame(text: string): string {
    const body = text.replace(/-----(?:BEGIN|END) CERTIFICATE-----/gu, "");
    return body.includes("-----") ? body.trim() : body.replace(/\s+/gu, "");
}

/**
 * The typed certificates the server has already described: the saved ones and those of the read metadata.
 * @param text The typed text.
 * @param described The described certificates.
 * @returns The descriptions in the typed order.
 */
export function describedCertificates(text: string, described: readonly SamlCertificateDto[]): SamlCertificateDto[] {
    return splitCertificates(text).flatMap((content) => described.find((certificate) => certificate.content === content) ?? []);
}

/**
 * Whether nothing signed with a certificate is accepted any more.
 * @param certificate The certificate.
 * @param now The moment.
 * @returns The result.
 */
export function isExpired(certificate: SamlCertificateDto, now: Date = new Date()): boolean {
    return new Date(certificate.notAfter) <= now;
}

/** How long before its end a certificate is marked: the server degrades its readiness over a provider's last one then. */
const endsSoonDays = 30;

/**
 * Whether a certificate still counts but ends within a month: the provider's next one should stand beside it by then.
 * @param certificate The certificate.
 * @param now The moment.
 * @returns The result.
 */
export function endsSoon(certificate: SamlCertificateDto, now: Date = new Date()): boolean {
    const left = new Date(certificate.notAfter).getTime() - now.getTime();
    return left > 0 && left < endsSoonDays * 24 * 60 * 60 * 1000;
}

/**
 * Whether a text looks like an address a browser opens: https without a user's name or a fragment.
 * @param value The typed address.
 * @returns Whether to send it.
 */
export function isBrowserAddress(value: string): boolean {
    const url = URL.parse(value.trim());
    return url?.protocol === "https:" && url.hash === "" && url.username === "";
}
