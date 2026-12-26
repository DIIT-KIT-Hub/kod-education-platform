import { existsSync, mkdirSync, readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

/**
 * The folder of the tests' own state (authenticator keys, the demo password of a local server, its mail): `e2e/.state`,
 * or `E2E_STATE_DIR` for a run against another server than the one `pnpm e2e:server` starts (its accounts have other
 * authenticator keys).
 */
export const stateFolder = process.env.E2E_STATE_DIR ?? join(dirname(fileURLToPath(import.meta.url)), "..", ".state");

mkdirSync(join(stateFolder, "accounts"), { recursive: true });

/** The address of the server under test. */
export const baseUrl = process.env.E2E_BASE_URL ?? "https://localhost:7181";

/** The e-mail pickup folder of the server (activation codes are read from its `.eml` files). */
export const mailFolder = process.env.E2E_MAIL_DIR ?? join(stateFolder, "mail");

/**
 * The demo password of the server: `E2E_PASSWORD`, else the one `pnpm e2e:server` generated.
 * @returns The password.
 */
export function demoPassword(): string {
    if (process.env.E2E_PASSWORD) {
        return process.env.E2E_PASSWORD;
    }

    const file = join(stateFolder, "password.txt");
    if (!existsSync(file)) {
        throw new Error("Set E2E_PASSWORD (the server's Seed:DemoPassword) or start the server with pnpm e2e:server.");
    }

    return readFileSync(file, "utf8").trim();
}
