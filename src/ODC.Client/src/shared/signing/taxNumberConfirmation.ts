import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { SignFile, SignResult } from "./client";

/**
 * Signs bytes as an enveloped CAdES signature with the key the wizard read (a file key in the worker or a key on a
 * secure carrier): the caller picks the client and the algorithm.
 */
export type ChallengeSigner = (files: SignFile[]) => Promise<SignResult>;

/**
 * Shows the person the statement the key is about to sign and waits for their answer: resolves `true` when they agreed
 * to sign exactly this text, `false` when they declined.
 */
export type StatementApproval = (text: string) => Promise<boolean>;

/**
 * Thrown when the person declined to sign the statement: nothing was signed and nothing was sent.
 */
export class TaxNumberStatementDeclined extends Error {
    /**
     * Creates the error.
     */
    constructor() {
        super("The statement binding the taxpayer number was not signed.");
        this.name = "TaxNumberStatementDeclined";
    }
}

/**
 * Thrown when the statement the server sent cannot be shown as exactly the bytes that would be signed (not UTF-8, or
 * text that does not encode back to the same bytes): nothing is signed then.
 */
export class TaxNumberStatementUnreadable extends Error {
    /**
     * Creates the error.
     */
    constructor() {
        super("The statement binding the taxpayer number cannot be shown as it would be signed.");
        this.name = "TaxNumberStatementUnreadable";
    }
}

/** The name the challenge is signed under (inside the signature it names nothing the server reads). */
const challengeName = "odc-tax-number-confirmation.txt";

/**
 * Binds the person's taxpayer number (РНОКПП) to their account before their first signature (review R2-V01): the
 * server issues a statement naming the cabinet (its name and address), the number, the account (its e-mail and
 * identifier), a one-time code and the moment; the person reads it whole and agrees (`approve`, reviews R2-W02,
 * R3-W06, R6-W01: the key signed it unseen), and only then the key that is about to sign signs exactly those bytes as an
 * enveloped CAdES signature. The server verifies that signature like a document's — the certificate must carry the
 * account's number — before it records the binding. An account whose number is bound already answers `confirmed` and
 * nothing is shown or signed. A refusal (another account confirmed the number, a key of another person, an untrusted
 * certificate) is thrown as the server's error, before the real signature is made; a declined statement throws
 * {@link TaxNumberStatementDeclined}.
 * @param sign Signs the challenge with the read key.
 * @param approve Shows the statement and waits for the person's answer.
 * @returns Whether a confirmation was made now (false when the number was bound already).
 */
export async function confirmTaxNumber(sign: ChallengeSigner, approve: StatementApproval): Promise<boolean> {
    const challenge = await unwrap(api.POST("/api/v1/signing/tax-number/challenge"));
    if (challenge.confirmed || !challenge.challenge || !challenge.data) {
        return false;
    }

    const data = fromBase64(challenge.data);
    const text = statementText(data);
    if (!(await approve(text))) {
        throw new TaxNumberStatementDeclined();
    }

    const signed = await sign([{ name: challengeName, data: data.buffer }]);
    await unwrap(
        api.POST("/api/v1/signing/tax-number/confirmation", {
            body: { challenge: challenge.challenge, signature: toBase64(signed.signature) },
        }),
    );
    return true;
}

/**
 * Reads the statement as the person will see it: UTF-8 kept whole (a byte-order mark too), and only when the text
 * encodes back to exactly the same bytes, so what is shown is what is signed.
 * @param data The bytes the key would sign.
 * @returns The text.
 */
export function statementText(data: Uint8Array): string {
    let text: string;
    try {
        text = new TextDecoder("utf-8", { fatal: true, ignoreBOM: true }).decode(data);
    } catch {
        throw new TaxNumberStatementUnreadable();
    }

    const again = new TextEncoder().encode(text);
    if (again.length !== data.length || again.some((byte, index) => byte !== data[index])) {
        throw new TaxNumberStatementUnreadable();
    }

    return text;
}

/**
 * Decodes base64.
 * @param text The base64.
 * @returns The bytes.
 */
export function fromBase64(text: string): Uint8Array<ArrayBuffer> {
    const binary = atob(text);
    const bytes = new Uint8Array(binary.length);
    for (let index = 0; index < binary.length; index++) {
        bytes[index] = binary.charCodeAt(index);
    }

    return bytes;
}

/**
 * Encodes bytes as base64, in chunks so a large signature does not overflow the arguments of one call.
 * @param bytes The bytes.
 * @returns The base64.
 */
export function toBase64(bytes: Uint8Array): string {
    let binary = "";
    const chunk = 0x8000;
    for (let start = 0; start < bytes.length; start += chunk) {
        binary += String.fromCharCode(...bytes.subarray(start, start + chunk));
    }

    return btoa(binary);
}
