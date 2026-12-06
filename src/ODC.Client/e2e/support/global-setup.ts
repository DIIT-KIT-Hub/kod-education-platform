import { randomBytes } from "node:crypto";
import { request, type APIRequestContext } from "@playwright/test";
import { accounts, callApi, confirmSignIn, ensurePhoto, readAccount, rememberAccount } from "./accounts";
import { baseUrl } from "./environment";
import { codeFromMail } from "./mail";

/**
 * Waits until the server answers (a fresh start migrates and seeds the databases first).
 * @param api The request context.
 */
async function waitForServer(api: APIRequestContext): Promise<void> {
    const deadline = Date.now() + 180_000;
    while (Date.now() < deadline) {
        try {
            if ((await api.get("/health/live")).ok()) {
                return;
            }
        } catch {
            // Not listening yet.
        }

        await new Promise((resolve) => setTimeout(resolve, 1000));
    }

    throw new Error(`The server at ${baseUrl} did not answer: start it with pnpm e2e:server.`);
}

/**
 * Activates the platform administrator the way a new person does (e-mail, code from the mail, a password of their own,
 * an authenticator, a photo), once per database: the seeded administrator has no password.
 * @param api The request context.
 */
async function activateAdministrator(api: APIRequestContext): Promise<void> {
    const email = accounts.admin;
    const { password: known, authenticatorKey } = readAccount(email);
    // Activated by an earlier run: several runs may start at once, and a sign-in here would spend a one-time code.
    if (known && authenticatorKey) {
        return;
    }

    if (known) {
        const login = await callApi(api, "POST", "/api/v1/auth/login", { email, password: known, rememberMe: false });
        if (login.status === 200) {
            await confirmSignIn(api, email, login.body?.["next"]);
            await ensurePhoto(api);
            return;
        }
    }

    const since = Date.now();
    const started = await callApi(api, "POST", "/api/v1/auth/activation", { email });
    if (started.status >= 300) {
        throw new Error(`Activation of ${email} refused: ${JSON.stringify(started.body)}`);
    }

    const verified = await callApi(api, "POST", "/api/v1/auth/activation/code", { code: await codeFromMail(email, since) });
    if (verified.status >= 300) {
        throw new Error(
            `${email} is already active with a password the tests do not know (or the code was refused: ${JSON.stringify(verified.body)}). ` +
                "Drop the tests' database and e2e/.state, then start pnpm e2e:server again.",
        );
    }

    const password = `Adm-${randomBytes(12).toString("base64url")}-7q`;
    const set = await callApi(api, "POST", "/api/v1/auth/activation/password", { newPassword: password });
    if (set.status !== 200) {
        throw new Error(`Setting the password of ${email} refused: ${JSON.stringify(set.body)}`);
    }

    rememberAccount(email, { password });
    await confirmSignIn(api, email, set.body?.["next"]);
    await ensurePhoto(api);
}

/**
 * Prepares a run: waits for the server and activates the platform administrator.
 */
export default async function globalSetup(): Promise<void> {
    const api = await request.newContext({ baseURL: baseUrl, ignoreHTTPSErrors: true });
    try {
        await waitForServer(api);
        await activateAdministrator(api);
    } finally {
        await api.dispose();
    }
}
