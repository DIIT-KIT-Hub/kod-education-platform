/**
 * Passkeys (WebAuthn): the server's options and the browser's answers travel as JSON with base64url bytes, the browser's
 * own interface takes and gives buffers. The conversions are written out: not every browser the cabinet supports has
 * `parseCreationOptionsFromJSON` and `toJSON`, and some password managers answer with objects that lack the latter.
 */

/**
 * Why the browser gave no passkey: the person closed the window, waited too long or has none here (browsers do not tell
 * these apart), or the device already holds a passkey of this account.
 */
export type PasskeyRefusal = "cancelled" | "exists";

/**
 * A descriptor of a passkey in the server's options.
 */
interface DescriptorJson {
    /** The kind of credential. */
    readonly type: PublicKeyCredentialType;
    /** The identifier (base64url). */
    readonly id: string;
    /** How the browser reaches the device. */
    readonly transports?: AuthenticatorTransport[];
}

/**
 * The server's options of a new passkey.
 */
type CreationJson = Omit<PublicKeyCredentialCreationOptions, "challenge" | "user" | "excludeCredentials"> & {
    /** The random challenge (base64url). */
    readonly challenge: string;
    /** The account, its identifier as base64url. */
    readonly user: { readonly id: string; readonly name: string; readonly displayName: string };
    /** The passkeys the account has. */
    readonly excludeCredentials?: readonly DescriptorJson[];
};

/**
 * The server's options of a sign-in.
 */
type RequestJson = Omit<PublicKeyCredentialRequestOptions, "challenge" | "allowCredentials"> & {
    /** The random challenge (base64url). */
    readonly challenge: string;
    /** The passkeys to choose among (none: whichever the device holds for the cabinet). */
    readonly allowCredentials?: readonly DescriptorJson[];
};

/**
 * Whether this browser can use passkeys.
 * @returns True when it can.
 */
export function supportsPasskeys(): boolean {
    return typeof window.PublicKeyCredential === "function" && typeof navigator.credentials?.get === "function";
}

/**
 * Asks the person's device for a new passkey.
 * @param options The server's options (JSON).
 * @returns The answer for the server (JSON).
 */
export async function createPasskey(options: string): Promise<string> {
    const json = JSON.parse(options) as CreationJson;
    const credential = await navigator.credentials.create({
        publicKey: {
            ...json,
            challenge: fromBase64Url(json.challenge),
            user: { ...json.user, id: fromBase64Url(json.user.id) },
            excludeCredentials: json.excludeCredentials?.map(toDescriptor),
        },
    });
    const made = credential as PublicKeyCredential;
    const response = made.response as AuthenticatorAttestationResponse;
    return toAnswer(made, {
        attestationObject: toBase64Url(response.attestationObject),
        transports: response.getTransports?.() ?? [],
    });
}

/**
 * Asks the person's device to sign in with a passkey it holds for the cabinet.
 * @param options The server's options (JSON).
 * @returns The answer for the server (JSON).
 */
export async function usePasskey(options: string): Promise<string> {
    const json = JSON.parse(options) as RequestJson;
    const credential = await navigator.credentials.get({
        publicKey: {
            ...json,
            challenge: fromBase64Url(json.challenge),
            allowCredentials: json.allowCredentials?.map(toDescriptor),
        },
    });
    const used = credential as PublicKeyCredential;
    const response = used.response as AuthenticatorAssertionResponse;
    return toAnswer(used, {
        authenticatorData: toBase64Url(response.authenticatorData),
        signature: toBase64Url(response.signature),
        userHandle: response.userHandle ? toBase64Url(response.userHandle) : null,
    });
}

/**
 * Tells the browser's refusals apart from other failures.
 * @param failure What was thrown.
 * @returns The refusal, or null for any other failure.
 */
export function passkeyRefusal(failure: unknown): PasskeyRefusal | null {
    if (!(failure instanceof DOMException)) {
        return null;
    }

    if (failure.name === "InvalidStateError") {
        return "exists";
    }

    return failure.name === "NotAllowedError" || failure.name === "AbortError" ? "cancelled" : null;
}

/**
 * Writes the browser's answer as the server reads it.
 * @param credential The browser's answer.
 * @param response What the device said besides the browser's data.
 * @returns The JSON.
 */
function toAnswer(credential: PublicKeyCredential, response: Readonly<Record<string, unknown>>): string {
    return JSON.stringify({
        id: credential.id,
        rawId: toBase64Url(credential.rawId),
        type: credential.type,
        authenticatorAttachment: credential.authenticatorAttachment,
        clientExtensionResults: {},
        response: { clientDataJSON: toBase64Url(credential.response.clientDataJSON), ...response },
    });
}

/**
 * Reads a descriptor of a passkey.
 * @param json The server's descriptor.
 * @returns The browser's one.
 */
function toDescriptor(json: DescriptorJson): PublicKeyCredentialDescriptor {
    return { ...json, id: fromBase64Url(json.id) };
}

/**
 * Reads base64url bytes.
 * @param text The text.
 * @returns The bytes.
 */
function fromBase64Url(text: string): Uint8Array<ArrayBuffer> {
    const base64 = text.replaceAll("-", "+").replaceAll("_", "/");
    return Uint8Array.from(atob(base64), (char) => char.charCodeAt(0));
}

/**
 * Writes bytes as base64url without padding.
 * @param buffer The bytes.
 * @returns The text.
 */
export function toBase64Url(buffer: ArrayBuffer): string {
    const binary = Array.from(new Uint8Array(buffer), (byte) => String.fromCharCode(byte)).join("");
    return btoa(binary).replaceAll("+", "-").replaceAll("/", "_").replaceAll("=", "");
}
