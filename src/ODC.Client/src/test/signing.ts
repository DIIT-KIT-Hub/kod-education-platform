import { screen, within } from "@testing-library/react";
import { expect } from "vitest";
import type {
    KeyCertificate,
    KeyOwner,
    SignAlgorithm,
    SignFile,
    SignFormat,
    SignLevel,
    SignPackaging,
    SignResult,
    VerifyResult,
} from "@/shared/signing/client";
import type { KeyDevice, TokenMissing } from "@/shared/signing/token";

/**
 * A call the page made to the signing worker.
 */
export type SigningCall =
    | { readonly command: "init" }
    | {
          readonly command: "readKey";
          readonly fileName: string;
          readonly password: string;
          readonly provider: number;
          readonly certificates: number;
      }
    | {
          readonly command: "sign";
          readonly format: SignFormat;
          readonly packaging: SignPackaging;
          readonly level: SignLevel;
          readonly algorithm: SignAlgorithm;
          readonly files: readonly { readonly name: string; readonly text: string }[];
          readonly previous: { readonly text: string; readonly signatures: number } | null;
      }
    | { readonly command: "verify"; readonly files: readonly string[] }
    | { readonly command: "reset" }
    | { readonly command: "dispose" }
    | { readonly command: "token.devices" }
    | { readonly command: "token.readKey"; readonly device: string; readonly pin: string }
    | {
          readonly command: "token.sign";
          readonly format: SignFormat;
          readonly level: SignLevel;
          readonly algorithm: SignAlgorithm;
          readonly files: readonly string[];
          readonly previous: { readonly text: string; readonly signatures: number } | null;
      }
    | { readonly command: "token.reset" }
    | { readonly command: "token.dispose" };

/**
 * The owner of the test key.
 * @returns The owner.
 */
export function makeKeyOwner(): KeyOwner {
    return {
        fullName: "Шевченко Тарас Григорович",
        commonName: "Шевченко Тарас Григорович",
        organization: "КОД",
        title: "Інженер",
        drfo: "1234567890",
        edrpou: null,
        issuer: "Тестовий надавач",
        serial: "0A1B2C",
        validFrom: "2026-01-01T00:00:00Z",
        validTo: "2027-01-01T00:00:00Z",
    };
}

/**
 * The certificates of a DSTU 4145 key as the library lists them: the signing one (digital signature and
 * non-repudiation) and the key agreement one.
 * @returns The certificates.
 */
export function makeKeyCertificates(): KeyCertificate[] {
    return [
        {
            usage: 0x10,
            keyType: "DSTU4145",
            serial: "5E984D526F82F38F0400000036CB1F01CDB1B305",
            issuer: "Тестовий надавач",
            validFrom: "2026-01-01T00:00:00Z",
            validTo: "2028-01-01T00:00:00Z",
            data: new Uint8Array([0x30, 0x82, 0x10]),
        },
        {
            usage: 0x03,
            keyType: "DSTU4145",
            serial: "5E984D526F82F38F0400000036CB1F01CCB1B305",
            issuer: "Тестовий надавач",
            validFrom: "2026-01-01T00:00:00Z",
            validTo: "2028-01-01T00:00:00Z",
            data: new Uint8Array([0x30, 0x82, 0x03]),
        },
    ];
}

/**
 * What the fake worker answers and what it was asked; {@link resetSigning} before each test.
 */
export const signing = {
    /** The provider names the library reports. */
    providers: ["Тестовий надавач"] as readonly string[],
    /** A failure of loading the library, or null. */
    initFailure: null as Error | null,
    /** A failure of reading the key, or null. */
    readKeyFailure: null as Error | null,
    /** The owner a read key names, or null for {@link makeKeyOwner}. */
    owner: null as KeyOwner | null,
    /** A failure of signing, or null. */
    signFailure: null as Error | null,
    /** The signature the worker makes. */
    signature: new Uint8Array([0x30, 0x82, 0x01]),
    /** What a verification finds, or null when it fails. */
    verifyResult: null as VerifyResult | null,
    /** A failure of a verification (used when there is no result). */
    verifyFailure: new Error("Not scripted."),
    /** What the IIT web library misses on the computer (keys on secure carriers), or null when it answers. */
    tokenMissing: null as TokenMissing | null,
    /** The carriers it sees. */
    tokenDevices: [{ id: "2:0", type: "е.ключ ІІТ Алмаз-1К", device: "0001" }] as readonly KeyDevice[],
    /** A failure of reading the key on a carrier, or null. */
    tokenReadFailure: null as Error | null,
    /** The calls of every client, in order. */
    calls: [] as SigningCall[],
};

/**
 * Restores the default answers and forgets the calls.
 */
export function resetSigning(): void {
    signing.providers = ["Тестовий надавач"];
    signing.initFailure = null;
    signing.readKeyFailure = null;
    signing.owner = null;
    signing.signFailure = null;
    signing.signature = new Uint8Array([0x30, 0x82, 0x01]);
    signing.verifyResult = null;
    signing.verifyFailure = new Error("Not scripted.");
    signing.tokenMissing = null;
    signing.tokenDevices = [{ id: "2:0", type: "е.ключ ІІТ Алмаз-1К", device: "0001" }];
    signing.tokenReadFailure = null;
    signing.calls = [];
}

/**
 * The commands the page sent, in order.
 * @returns The command names.
 */
export function signingCommands(): string[] {
    return signing.calls.map((call) => call.command);
}

/** Decodes a buffer as text. */
const text = (data: ArrayBuffer) => new TextDecoder().decode(data);

/**
 * Stands in for `SigningClient` (the Web Worker with the IIT library, which a test cannot load): the same methods,
 * answering from {@link signing}. Use it with
 * `vi.mock("@/shared/signing/client", async (original) => ({ ...(await original()), SigningClient: (await import("@/test/signing")).FakeSigningClient }))`.
 */
export class FakeSigningClient {
    /**
     * Loads the library.
     * @returns The providers.
     */
    init(): Promise<{ providers: string[] }> {
        signing.calls.push({ command: "init" });
        return signing.initFailure ? Promise.reject(signing.initFailure) : Promise.resolve({ providers: [...signing.providers] });
    }

    /**
     * Reads a key.
     * @param fileName The key file name.
     * @param _key The key container.
     * @param password The password.
     * @param provider The provider index.
     * @param certificates The certificate files.
     * @returns The owner.
     */
    readKey(fileName: string, _key: ArrayBuffer, password: string, provider: number, certificates: ArrayBuffer[]): Promise<KeyOwner> {
        signing.calls.push({ command: "readKey", fileName, password, provider, certificates: certificates.length });
        return signing.readKeyFailure ? Promise.reject(signing.readKeyFailure) : Promise.resolve(signing.owner ?? makeKeyOwner());
    }

    /**
     * Signs.
     * @param format The format.
     * @param packaging The packaging.
     * @param level The level.
     * @param algorithm The algorithm of a DSTU 4145 key.
     * @param files The files.
     * @param previous The signed version to add to.
     * @returns The signature.
     */
    sign(
        format: SignFormat,
        packaging: SignPackaging,
        level: SignLevel,
        algorithm: SignAlgorithm,
        files: readonly SignFile[],
        previous: { readonly data: ArrayBuffer; readonly signatures: number } | null,
    ): Promise<SignResult> {
        signing.calls.push({
            command: "sign",
            format,
            packaging,
            level,
            algorithm,
            files: files.map((file) => ({ name: file.name, text: text(file.data) })),
            previous: previous ? { text: text(previous.data), signatures: previous.signatures } : null,
        });
        return signing.signFailure
            ? Promise.reject(signing.signFailure)
            : Promise.resolve({ signature: signing.signature, signedAt: "2026-12-01T10:00:00Z" });
    }

    /**
     * Checks a signed version (for a key on a secure carrier).
     * @returns Resolves at once.
     */
    checkPrevious(): Promise<void> {
        return Promise.resolve();
    }

    /**
     * Verifies a signature container.
     * @param files The container and the signed file.
     * @returns {@link signing}.verifyResult, else fails with {@link signing}.verifyFailure.
     */
    verify(files: readonly SignFile[]): Promise<VerifyResult> {
        signing.calls.push({ command: "verify", files: files.map((file) => file.name) });
        return signing.verifyResult ? Promise.resolve(signing.verifyResult) : Promise.reject(signing.verifyFailure);
    }

    /**
     * Releases the key.
     * @returns Resolves at once.
     */
    resetKey(): Promise<void> {
        signing.calls.push({ command: "reset" });
        return Promise.resolve();
    }

    /**
     * Ends the worker.
     */
    dispose(): void {
        signing.calls.push({ command: "dispose" });
    }
}

/**
 * Stands in for `TokenSigningClient` (the IIT web library on the computer, which a test has not): the same methods,
 * answering from {@link signing}. Pass it as the `token` of a panel, or
 * `vi.mock("@/shared/signing/token", async (original) => ({ ...(await original()), TokenSigningClient: (await import("@/test/signing")).FakeTokenClient }))`.
 */
export class FakeTokenClient {
    /**
     * Lists the carriers.
     * @returns {@link signing}.tokenDevices, or fails with what is missing.
     */
    async devices(): Promise<KeyDevice[]> {
        signing.calls.push({ command: "token.devices" });
        if (signing.tokenMissing) {
            // Loaded when called: a mock of the token module imports this file while it is being built.
            const { TokenUnavailableError } = await import("@/shared/signing/token");
            throw new TokenUnavailableError(signing.tokenMissing);
        }

        return [...signing.tokenDevices];
    }

    /**
     * Reads the key on a carrier.
     * @param device The carrier.
     * @param pin The PIN.
     * @returns The owner.
     */
    readKey(device: string, pin: string): Promise<KeyOwner> {
        signing.calls.push({ command: "token.readKey", device, pin });
        return signing.tokenReadFailure ? Promise.reject(signing.tokenReadFailure) : Promise.resolve(makeKeyOwner());
    }

    /**
     * Signs.
     * @param format The format.
     * @param _packaging The packaging.
     * @param level The level.
     * @param algorithm The algorithm of a DSTU 4145 key.
     * @param files The files.
     * @param previous The signed version to add to.
     * @returns The signature.
     */
    sign(
        format: SignFormat,
        _packaging: SignPackaging,
        level: SignLevel,
        algorithm: SignAlgorithm,
        files: readonly SignFile[],
        previous: { readonly data: ArrayBuffer; readonly signatures: number } | null,
    ): Promise<SignResult> {
        signing.calls.push({
            command: "token.sign",
            format,
            level,
            algorithm,
            files: files.map((file) => file.name),
            previous: previous ? { text: text(previous.data), signatures: previous.signatures } : null,
        });
        return signing.signFailure
            ? Promise.reject(signing.signFailure)
            : Promise.resolve({ signature: signing.signature, signedAt: "2026-12-01T10:00:00Z" });
    }

    /**
     * Releases the key.
     * @returns Resolves at once.
     */
    resetKey(): Promise<void> {
        signing.calls.push({ command: "token.reset" });
        return Promise.resolve();
    }

    /**
     * Forgets the carriers.
     */
    dispose(): void {
        signing.calls.push({ command: "token.dispose" });
    }
}

/**
 * What clicks for a test: the `user` of `renderPage`.
 */
export interface Clicker {
    /** Clicks an element. */
    readonly click: (element: Element) => Promise<void>;
}

/**
 * The list of a drop-down (`Select`) found by its label, while it is open.
 * @param combobox The drop-down's button.
 * @returns Queries within its list.
 */
function listOf(combobox: HTMLElement) {
    return within(document.getElementById(combobox.getAttribute("aria-controls") ?? "") as HTMLElement);
}

/**
 * Reads the options a drop-down (`Select`) offers: opens it, reads them in order and closes it again.
 * @param user Clicks.
 * @param label The drop-down's label.
 * @returns The texts of the options.
 */
export async function optionsOf(user: Clicker, label: string): Promise<string[]> {
    const combobox = screen.getByRole("combobox", { name: label });
    await user.click(combobox);
    const options = listOf(combobox)
        .getAllByRole("option")
        .map((option) => option.textContent ?? "");
    await user.click(combobox);
    return options;
}

/**
 * Chooses an option of a drop-down (`Select`) found by its label.
 * @param user Clicks.
 * @param label The drop-down's label.
 * @param option The option's text.
 */
export async function chooseOption(user: Clicker, label: string, option: string | RegExp): Promise<void> {
    const combobox = screen.getByRole("combobox", { name: label });
    await user.click(combobox);
    await user.click(listOf(combobox).getByRole("option", { name: option }));
}

/** The label of the format choice of `SignatureChoice` (a drop-down, as in Дія). */
export const formatChoice = "Виберіть, в якому форматі підписати документ";

/**
 * Reads the formats the format choice offers, each by the name its option begins with (`XAdES`, `PAdES`, `CAdES`,
 * `ASIC-E`, `ASIC-S`).
 * @param user Clicks.
 * @returns The names, in order.
 */
export async function formatsOffered(user: Clicker): Promise<string[]> {
    return (await optionsOf(user, formatChoice)).map((text) => text.slice(0, text.indexOf(".")));
}

/**
 * Chooses a format by the name its option begins with.
 * @param user Clicks.
 * @param name The name (`ASIC-E`).
 */
export async function chooseFormat(user: Clicker, name: string): Promise<void> {
    await chooseOption(user, formatChoice, new RegExp(`^${name}\\.`));
}

/**
 * Says which format is chosen, by the name its option begins with.
 * @param name The name (`CAdES`).
 */
export function expectFormat(name: string): void {
    expect(screen.getByRole("combobox", { name: formatChoice }).textContent ?? "").toMatch(new RegExp(`^${name}\\.`));
}
