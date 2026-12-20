import { vi } from "vitest";

/**
 * Gives the page a browser that knows passkeys (jsdom has none), for one test.
 * @param answers What the browser does when asked for a new passkey and for a sign-in.
 * @returns The recorded calls.
 */
export function mockPasskeys(answers: { readonly create?: () => Promise<unknown>; readonly get?: () => Promise<unknown> } = {}) {
    const create = vi.fn<(options: CredentialCreationOptions) => Promise<unknown>>(answers.create ?? (() => Promise.resolve(made)));
    const get = vi.fn<(options: CredentialRequestOptions) => Promise<unknown>>(answers.get ?? (() => Promise.resolve(used)));
    vi.stubGlobal("PublicKeyCredential", vi.fn());
    Object.defineProperty(navigator, "credentials", { configurable: true, value: { create, get } });
    return { create, get };
}

/**
 * Takes the passkeys away again.
 */
export function forgetPasskeys(): void {
    vi.unstubAllGlobals();
    Reflect.deleteProperty(navigator, "credentials");
}

/**
 * Bytes as the browser gives them.
 * @param values The bytes.
 * @returns The buffer.
 */
function bytes(...values: number[]): ArrayBuffer {
    return Uint8Array.from(values).buffer;
}

/** A new passkey. */
const made = {
    id: "-_8",
    rawId: bytes(251, 255),
    type: "public-key",
    authenticatorAttachment: "platform",
    response: { clientDataJSON: bytes(1), attestationObject: bytes(2, 3), getTransports: () => ["internal"] },
};

/** A passkey that signed in. */
const used = {
    id: "-_8",
    rawId: bytes(251, 255),
    type: "public-key",
    authenticatorAttachment: "platform",
    response: { clientDataJSON: bytes(1), authenticatorData: bytes(4), signature: bytes(5), userHandle: bytes(6) },
};
