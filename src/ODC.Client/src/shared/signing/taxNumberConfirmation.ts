import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { SignFile, SignResult } from "./client";

/**
 * Signs bytes as an enveloped CAdES signature with the key the wizard read (a file key in the worker or a key on a
 * secure carrier): the caller picks the client and the algorithm.
 */
export type ChallengeSigner = (files: SignFile[]) => Promise<SignResult>;

/** The name the challenge is signed under (inside the signature it names nothing the server reads). */
const challengeName = "odc-tax-number-confirmation.txt";

/**
 * Binds the person's taxpayer number (РНОКПП) to their account before their first signature (review R2-V01): the
 * server issues a statement naming the number, the account and a one-time code; the key that is about to sign signs
 * it as an enveloped CAdES signature, and the server verifies that signature like a document's — the certificate
 * must carry the account's number — before it records the binding. An account whose number is bound already answers
 * `confirmed` and nothing is signed. A refusal (another account confirmed the number, a key of another person, an
 * untrusted certificate) is thrown as the server's error, before the real signature is made.
 * @param sign Signs the challenge with the read key.
 * @returns Whether a confirmation was made now (false when the number was bound already).
 */
export async function confirmTaxNumber(sign: ChallengeSigner): Promise<boolean> {
    const challenge = await unwrap(api.POST("/api/v1/signing/tax-number/challenge"));
    if (challenge.confirmed || !challenge.challenge || !challenge.data) {
        return false;
    }

    const data = fromBase64(challenge.data);
    const signed = await sign([{ name: challengeName, data: data.buffer }]);
    await unwrap(
        api.POST("/api/v1/signing/tax-number/confirmation", {
            body: { challenge: challenge.challenge, signature: toBase64(signed.signature) },
        }),
    );
    return true;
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
