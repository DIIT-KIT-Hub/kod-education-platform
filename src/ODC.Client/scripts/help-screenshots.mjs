// Takes the screenshots of the manual (src/features/help/images/<language>/<name>.webp) from a running cabinet with
// demo data, in both languages, in the light theme. Each shows only the part the page writes about (a window, a form, the
// page without the menu), so its text stays readable in the column of the manual, at two pixels per CSS pixel for sharp
// text; images/sizes.json gets the CSS size of each. It drives a headless Microsoft Edge (or Chrome) over the DevTools
// protocol, so it needs no packages.
//
// Run it against your own verification instance (never the production one), with an account that holds every
// permission:
//   ODC_URL=https://localhost:7181 ODC_EMAIL=admin@odc.local ODC_PASSWORD=… ODC_TOTP_KEY="abcd efgh …" \
//     node scripts/help-screenshots.mjs [name …]
// (`scripts/help-demo.mjs` does it all against the server of the end-to-end tests: the demo data, the account, the run.)
// An account that does not administer every organization takes only the pictures of its own requests (`authorShots`).
// Names limit the run to some screenshots. The account's language is set back to Ukrainian at the end.
import { spawn } from "node:child_process";
import { createHmac } from "node:crypto";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const base = (process.env.ODC_URL ?? "https://localhost:7181").replace(/\/$/, "");
const email = process.env.ODC_EMAIL ?? "";
const password = process.env.ODC_PASSWORD ?? "";
const totpKey = (process.env.ODC_TOTP_KEY ?? "").replace(/\s/g, "").toUpperCase();
const only = new Set(process.argv.slice(2));
const output = join(dirname(fileURLToPath(import.meta.url)), "..", "src", "features", "help", "images");
const sizesFile = join(output, "sizes.json");
/** The window: the narrowest one that shows the menu beside the page, so a page is little wider than the manual's text. */
const width = 1024;
const height = 820;
/** Image pixels per CSS pixel. */
const density = 2;
/**
 * The window of the lists (`wide`): their tables turn into cards in a narrower one. The widest table, the register of
 * documents with a row that waits for the person, asks for some 63rem beside the menu and has a little to spare here.
 */
const wideWidth = 1500;
/** The page beside the menu, what most screenshots show: without the row that names the organization. */
const pageArea = "#main";
const organizationRow = "#main > div > section:first-child";
/** The form of a visitor's page, without the photo beside it. */
const visitorForm = "main > div:last-child";
/** The document of the pictures: it waits for the person and a colleague. */
const picturedDocument = "Наказ про затвердження графіка відпусток на 2027 рік";
/** The CSS size of each screenshot taken in this run ("uk/home": [width, height]). */
const sizes = new Map();

if (!email || !password || !totpKey) {
    console.error("Set ODC_EMAIL, ODC_PASSWORD and ODC_TOTP_KEY (see the comment at the top of the script).");
    process.exit(1);
}

/**
 * Computes the authenticator code of a time step (RFC 6238, SHA-1, 30 s, 6 digits).
 * @param step The time step.
 * @returns The code.
 */
function totp(step) {
    const alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    const bits = [...totpKey].map((c) => alphabet.indexOf(c).toString(2).padStart(5, "0")).join("");
    const key = Buffer.from(bits.match(/.{8}/g).map((b) => parseInt(b, 2)));
    const counter = Buffer.alloc(8);
    counter.writeBigUInt64BE(BigInt(step));
    const hmac = createHmac("sha1", key).update(counter).digest();
    const at = hmac[hmac.length - 1] & 15;
    return ((hmac.readUInt32BE(at) & 0x7fffffff) % 1_000_000).toString().padStart(6, "0");
}

/** What a JSON literal may still hold that would end a script or a line of the code it is placed in. */
const unsafeInCode = { "<": "\\u003C", ">": "\\u003E", "/": "\\u002F", "\u2028": "\\u2028", "\u2029": "\\u2029" };

/**
 * Writes a value as a JavaScript literal that is safe to place inside the code evaluated in the page (JSON with the
 * characters escaped that could end a script element or a line).
 * @param value The value.
 * @returns The literal.
 */
function literal(value) {
    return JSON.stringify(value).replace(/[<>/\u2028\u2029]/g, (c) => unsafeInCode[c]);
}

/**
 * Waits a while.
 * @param ms Milliseconds.
 * @returns A promise resolved after the delay.
 */
function sleep(ms) {
    return new Promise((resolve) => setTimeout(resolve, ms));
}

/**
 * Finds an installed Chromium browser.
 * @returns The executable.
 */
function browserPath() {
    const candidates = [
        process.env.ODC_BROWSER,
        "C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe",
        "C:\\Program Files\\Microsoft\\Edge\\Application\\msedge.exe",
        "C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe",
        "/usr/bin/google-chrome",
        "/usr/bin/chromium",
    ].filter(Boolean);
    const found = candidates.find((path) => existsSync(path));
    if (!found) {
        throw new Error("No Edge or Chrome found: set ODC_BROWSER to its executable.");
    }

    return found;
}

/**
 * A DevTools protocol session with one page.
 */
class Page {
    /**
     * Opens the connection.
     * @param socket The browser's WebSocket.
     * @param sessionId The page session.
     */
    constructor(socket, sessionId) {
        this.socket = socket;
        this.sessionId = sessionId;
    }

    /**
     * Sets the size of the window (at {@link density} pixels per CSS pixel).
     * @param windowWidth Its width in CSS pixels.
     * @param windowHeight Its height in CSS pixels.
     * @returns A promise resolved when set.
     */
    async resize(windowWidth, windowHeight = height) {
        this.width = windowWidth;
        this.height = windowHeight;
        const size = { width: windowWidth, height: windowHeight };
        await this.send("Emulation.setDeviceMetricsOverride", { ...size, deviceScaleFactor: density, mobile: false });
    }

    /**
     * Sends a command to the page.
     * @param method The protocol method.
     * @param params Its parameters.
     * @returns The result.
     */
    send(method, params = {}) {
        return this.socket.send(method, params, this.sessionId);
    }

    /**
     * Evaluates an expression in the page (awaiting a promise).
     * @param expression The JavaScript expression.
     * @returns Its value.
     */
    async evaluate(expression) {
        const { result, exceptionDetails } = await this.send("Runtime.evaluate", { expression, awaitPromise: true, returnByValue: true });
        if (exceptionDetails) {
            throw new Error(`${exceptionDetails.text}: ${exceptionDetails.exception?.description ?? expression}`);
        }

        return result.value;
    }

    /**
     * Waits until an expression is true.
     * @param expression The condition.
     * @param timeout How long to wait in milliseconds.
     * @returns A promise resolved when the condition holds.
     */
    async waitFor(expression, timeout = 20_000) {
        const until = Date.now() + timeout;
        while (Date.now() < until) {
            if (await this.evaluate(`Boolean(${expression})`).catch(() => false)) {
                return;
            }

            await sleep(150);
        }

        throw new Error(`Timed out waiting for ${expression}`);
    }

    /**
     * Opens an address and waits for a text (and for the skeletons to go).
     * @param path The address of the cabinet.
     * @param text A text the page shows when ready.
     * @returns A promise resolved when the page is ready.
     */
    async open(path, text) {
        await this.send("Page.navigate", { url: base + path });
        await this.waitFor(`document.readyState === "complete" && document.body.innerText.includes(${literal(text)})`);
        await this.settle();
    }

    /**
     * Waits for the loading placeholders and animations to finish.
     * @returns A promise resolved when the page is still.
     */
    async settle() {
        await this.waitFor(`!document.querySelector('[class*="skeleton" i], [aria-busy="true"]')`, 4000).catch(() => undefined);
        await sleep(900);
    }

    /**
     * Saves a screenshot of an element as far as the window shows it, or of the whole window.
     * @param file The file.
     * @param selector The element, or null for the window.
     * @param margin CSS pixels to keep around the element.
     * @returns The size in CSS pixels.
     */
    async capture(file, selector, margin = 0) {
        // The button that folds the menu overlaps the corner of the page beside it.
        const onlyPage = String(selector === pageArea);
        await this.evaluate(
            `document.querySelector('button[aria-controls="app-sidebar"]')?.style.setProperty("visibility", ${onlyPage} ? "hidden" : "visible")`,
        );
        // Without the round corners of a window, behind which its backdrop shows, and the focus ring of its first button.
        await this.evaluate(`(() => {
            document.querySelector("dialog[open]")?.style.setProperty("border-radius", "0");
            if (document.activeElement?.closest("dialog[open]")) document.activeElement.blur();
        })()`);
        const box = selector
            ? await this.evaluate(`(() => {
                const element = document.querySelector(${literal(selector)});
                if (!element) return null;
                const r = element.getBoundingClientRect();
                // The page area is as tall as the window: it ends under the last thing it holds.
                const last = element.matches(${literal(pageArea)}) ? Math.max(...[...element.querySelectorAll("*")].map((e) => e.getBoundingClientRect().bottom)) + 24 : r.bottom;
                const row = element.matches(${literal(pageArea)}) ? document.querySelector(${literal(organizationRow)}) : null;
                const top = row ? row.getBoundingClientRect().bottom : r.y;
                const m = ${margin};
                return { x: r.x - m, y: top - m, width: r.width + 2 * m, height: Math.min(r.bottom, last) - top + 2 * m };
            })()`)
            : { x: 0, y: 0, width: this.width, height: this.height };
        if (!box) {
            throw new Error(`No element ${selector}`);
        }

        const x = Math.max(0, Math.round(box.x));
        const y = Math.max(0, Math.round(box.y));
        const size = [Math.round(Math.min(this.width - x, box.width)), Math.round(Math.min(this.height - y, box.height))];
        const { data } = await this.send("Page.captureScreenshot", {
            format: "webp",
            quality: 78,
            clip: { x, y, width: size[0], height: size[1], scale: 1 },
        });
        mkdirSync(dirname(file), { recursive: true });
        writeHeld(file, Buffer.from(data, "base64"));
        return size;
    }

    /**
     * Fills an input the way a person does (React sees the change).
     * @param selector The input.
     * @param value The text.
     * @returns A promise resolved when typed.
     */
    async fill(selector, value) {
        await this.waitFor(`document.querySelector(${literal(selector)})`);
        await this.evaluate(`(() => {
            const input = document.querySelector(${literal(selector)});
            const setter = Object.getOwnPropertyDescriptor(Object.getPrototypeOf(input), "value").set;
            input.focus();
            setter.call(input, ${literal(value)});
            input.dispatchEvent(new Event("input", { bubbles: true }));
        })()`);
    }

    /**
     * Clicks the first button or link whose text contains a value.
     * @param text The text.
     * @returns A promise resolved after the click.
     */
    async click(text) {
        await this.waitFor(`[...document.querySelectorAll("button, a")].some((e) => e.innerText.includes(${literal(text)}))`);
        await this.evaluate(
            `(() => { const all = [...document.querySelectorAll("button, a")]; (all.find((e) => e.innerText.trim() === ${literal(text)}) ?? all.find((e) => e.innerText.includes(${literal(text)}))).click(); })()`,
        );
    }

    /**
     * Calls the API of the cabinet from the page (with the antiforgery token).
     * @param method The HTTP method.
     * @param path The API path.
     * @param body A JSON body or a FormData expression (as source text, prefixed with "form:").
     * @returns The JSON answer, or null.
     */
    async api(method, path, body) {
        const payload =
            typeof body === "string" && body.startsWith("form:")
                ? body.slice(5)
                : body === undefined
                  ? "undefined"
                  : `JSON.stringify(${literal(body)})`;
        return this.evaluate(`(async () => {
            const context = await (await fetch("/api/v1/auth/context")).json();
            const body = ${payload};
            const headers = { "X-CSRF-TOKEN": context.antiforgeryToken };
            if (typeof body === "string") headers["Content-Type"] = "application/json";
            const response = await fetch(${literal(path)}, { method: ${literal(method)}, headers, body });
            const text = await response.text();
            if (!response.ok) throw new Error(${literal(method + " " + path)} + " → " + response.status + " " + text.slice(0, 300));
            return text ? JSON.parse(text) : null;
        })()`);
    }
}

/**
 * Connects to the browser's DevTools WebSocket.
 * @param url The WebSocket address.
 * @returns The connection with a promise-based send.
 */
async function connect(url) {
    const ws = new WebSocket(url);
    await new Promise((resolve, reject) => {
        ws.onopen = resolve;
        ws.onerror = reject;
    });
    let id = 0;
    const pending = new Map();
    ws.onmessage = (event) => {
        const message = JSON.parse(event.data);
        if (message.id && pending.has(message.id)) {
            const { resolve, reject } = pending.get(message.id);
            pending.delete(message.id);
            if (message.error) {
                reject(new Error(message.error.message));
            } else {
                resolve(message.result);
            }
        }
    };

    return {
        send(method, params, sessionId) {
            const messageId = ++id;
            ws.send(JSON.stringify({ id: messageId, method, params, ...(sessionId ? { sessionId } : {}) }));
            return new Promise((resolve, reject) => pending.set(messageId, { resolve, reject }));
        },
        close() {
            ws.close();
        },
    };
}

/**
 * Signs the page in with the account of the script.
 * @param page The page.
 * @returns A promise resolved on the home page.
 */
async function signIn(page) {
    await page.open("/account/login", "КОД");
    await page.evaluate(`localStorage.setItem("odc-theme", "light"); localStorage.setItem("odc-sidebar", "expanded")`);
    await page.fill('input[type="email"]', email);
    await page.fill('input[type="password"]', password);
    await page.evaluate(`document.querySelector('form button[type="submit"]').click()`);
    await page.waitFor(`location.pathname.includes("login-2fa")`);
    const home = `location.pathname === "/"`;
    const step = Math.floor(Date.now() / 30_000);
    await page.fill("input[autocomplete='one-time-code'], input[inputmode='numeric']", totp(step));
    try {
        await page.waitFor(home, 10_000);
    } catch {
        // The code of a step works once, and whoever filled the demo data may have just used it: the next one is fresh.
        while (Math.floor(Date.now() / 30_000) === step) {
            await sleep(500);
        }

        await page.fill("input[autocomplete='one-time-code'], input[inputmode='numeric']", totp(Math.floor(Date.now() / 30_000)));
        await page.waitFor(home, 30_000);
    }
}

/**
 * Makes sure the demo data the screenshots show exists (a document waiting for the account's signature, a chat).
 * @param page The signed-in page.
 * @param me The signed-in person.
 * @returns The identifiers the screenshots open.
 */
async function prepare(page, me) {
    // Without a taxpayer number the signing window shows only a refusal, never the key form (a made-up number of the demo).
    if (!(await page.api("GET", "/api/v1/profile")).taxNumber) {
        await page.api("PUT", "/api/v1/profile/tax-number", { taxNumber: "9876543215" });
    }

    const documents = await page.api("GET", "/api/v1/documents?scope=AwaitingMe&page=1&pageSize=50");
    // Two signers show what a route is: another document waiting for the person may have one.
    let documentId = documents.items.find((document) => document.title === picturedDocument)?.id;
    if (!documentId) {
        const units = await page.api("GET", "/api/v1/documents/author-units");
        const colleague = (await page.api("GET", "/api/v1/documents/signers?term=" + encodeURIComponent("Бон")))[0];
        // A document names its type by identifier: the built-in order.
        const types = await page.api("GET", "/api/v1/document-types");
        const order = types.find((type) => type.code === "Order") ?? types[0];
        const pdf =
            "%PDF-1.4\\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj 2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj 3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]>>endobj\\ntrailer<</Root 1 0 R>>\\n%%EOF";
        const created = await page.api(
            "POST",
            "/api/v1/documents",
            `form:(() => { const f = new FormData();
                f.append("Title", ${literal(picturedDocument)});
                f.append("Description", "Прошу погодити графік відпусток працівників на наступний рік.");
                f.append("TypeId", ${literal(order.id)});
                f.append("OrganizationUnitId", ${literal(units[0].id)});
                f.append("Stages[0].Participants[0].UserId", ${literal(me.id)});
                f.append("Stages[0].Participants[0].Role", "Sign");
                ${
                    colleague
                        ? `f.append("Stages[1].Participants[0].UserId", ${literal(colleague.id)});
                f.append("Stages[1].Participants[0].Role", "Approve");`
                        : ""
                }
                f.append("Submit", "true");
                f.append("File", new File(["${pdf}"], "nakaz-vidpustky-2027.pdf", { type: "application/pdf" }));
                return f; })()`,
        );
        documentId = created.id;
    }

    if ((await page.api("GET", "/api/v1/saved-routes")).length === 0) {
        const signers = [];
        for (const name of ["Шевченко", "Бондаренко", "Ткаченко", "Мельник"]) {
            const found = (await page.api("GET", "/api/v1/documents/signers?term=" + encodeURIComponent(name)))[0];
            if (found) {
                signers.push(found.id);
            }
        }

        // The last person of a route signs, whoever stands before them approves; "Рахунки та акти" is one stage.
        const inTurn = (ids) =>
            ids.map((userId, index) => ({ participants: [{ userId, role: index === ids.length - 1 ? "Sign" : "Approve" }] }));
        for (const [name, isShared, stages] of [
            ["Кадрові накази", false, inTurn(signers.slice(0, 3))],
            ["Рахунки та акти", false, [{ participants: signers.slice(1, 3).map((userId) => ({ userId, role: "Sign" })) }]],
            ["Договори", true, inTurn(signers)],
            ["Відрядження", true, inTurn(signers.slice(0, 2))],
        ]) {
            await page.api("POST", "/api/v1/saved-routes", { name, isShared, stages, signatureInternational: false });
        }
    }

    const people = await page.api("GET", "/api/v1/chats/people?term=" + encodeURIComponent("Кова"));
    const chat = await page.api("POST", "/api/v1/chats/direct", { userId: people[0].id });
    const thread = await page.api("GET", `/api/v1/chats/${chat.id}/messages?limit=5`);
    if (thread.messages.length < 3) {
        for (const body of [
            "<p>Доброго дня! Надіслав Вам наказ про відпустки на підпис.</p>",
            "<p>Перевірте, будь ласка, дати в додатку — там є зміни для відділу кадрів.</p>",
            "<p><strong>Дякую!</strong> Якщо будуть питання — пишіть сюди.</p>",
        ]) {
            await page.api(
                "POST",
                `/api/v1/chats/${chat.id}/messages`,
                `form:(() => { const f = new FormData(); f.append("ClientId", crypto.randomUUID()); f.append("Body", ${literal(body)}); return f; })()`,
            );
        }
    }

    const tickets = await page.api("GET", "/api/v1/tickets?page=1&pageSize=5");
    if (tickets.items.length === 0) {
        await page.api(
            "POST",
            "/api/v1/tickets",
            `form:(() => { const f = new FormData(); f.append("Category", "Question"); f.append("Priority", "Normal"); f.append("Subject", "Як додати заступника до маршруту підписання?"); f.append("Description", "Потрібно, щоб документи міг підписувати заступник під час моєї відпустки."); return f; })()`,
        );
    }

    const articles = await page.api("GET", "/api/v1/news?page=1&pageSize=5");
    const units = await page.api("GET", "/api/v1/organization-units/list?page=1&pageSize=50");
    // A unit under the organization with units and people of its own: another one leaves a part of the page out.
    const allUnits = units.items ?? units;
    const inner = allUnits
        .filter((unit) => unit.parentName && allUnits.some((other) => other.parentName === unit.name))
        .sort((a, b) => b.staffCount - a.staffCount);
    const users = await page.api("GET", "/api/v1/users?page=1&pageSize=5");
    const roles = await page.api("GET", "/api/v1/roles?Page=1&PageSize=20");
    const organizations = await page.api("GET", "/api/v1/organizations");
    // The administrator's role holds every permission and shows no list of them: another one is pictured.
    const allRoles = roles.items ?? roles;
    const everyPermission = Math.max(...allRoles.map((role) => role.permissionCount));
    return {
        documentId,
        chatId: chat.id,
        articleSlug: articles.items[0]?.slug,
        unitId: inner[0]?.id,
        userId: users.items.find((user) => user.id !== me.id)?.id ?? me.id,
        roleId: allRoles.find((role) => role.permissionCount < everyPermission)?.id,
        organizationCode: organizations[0]?.code,
    };
}

/**
 * The screenshots: a name, the page, the text it shows when ready, the element to show (the page without the menu unless
 * named, null for the whole window), the height of the window when the usual one cuts off what the page writes about,
 * whether it needs the wide window of the lists and an optional step before the capture. Texts are given per language.
 * @param ids The identifiers of the demo data.
 * @returns The list.
 */
function shots(ids) {
    return [
        { name: "home", height: 1000, path: "/", ready: { uk: "Очікують на мене", en: "Waiting for me" }, crop: null },
        { name: "sidebar", path: "/", ready: { uk: "Головна", en: "Home" }, crop: "#app-sidebar" },
        { name: "documents-list", wide: true, path: "/documents", ready: { uk: "Документи", en: "Documents" } },
        { name: "documents-new", height: 960, path: "/documents/new", ready: { uk: "Новий документ", en: "New document" } },
        { name: "documents-saved-routes", path: "/documents/routes", ready: { uk: "Договори", en: "Договори" } },
        { name: "documents-card", height: 1020, path: `/documents/${ids.documentId}`, ready: { uk: "Маршрут", en: "route" } },
        {
            name: "documents-sign",
            height: 1240,
            path: `/documents/${ids.documentId}`,
            ready: { uk: "Підписати", en: "Sign" },
            before: async (page, language) => {
                await page.click(language === "uk" ? "Підписати" : "Sign");
                await page.waitFor(`document.querySelector("dialog[open]")`);
                await page.settle();
            },
            crop: "dialog[open]",
        },
        {
            name: "documents-reject",
            path: `/documents/${ids.documentId}`,
            ready: { uk: "Відмовити", en: "Decline" },
            before: async (page, language) => {
                await page.click(language === "uk" ? "Відмовити" : "Decline");
                await page.waitFor(`document.querySelector("dialog[open]")`);
                await page.settle();
            },
            crop: "dialog[open]",
        },
        { name: "signing-files", path: "/signing", ready: { uk: "Підписання файлів", en: "File signing" } },
        { name: "signing-verify", path: "/signing/verify", ready: { uk: "Перевір", en: "Verif" } },
        { name: "news-list", path: "/news", ready: { uk: "Новини", en: "News" } },
        { name: "news-article", height: 1360, path: `/news/${ids.articleSlug}`, ready: { uk: "Коментарі", en: "Comments" } },
        { name: "news-manage", wide: true, path: "/news/manage", ready: { uk: "Новини", en: "News" } },
        { name: "news-editor", path: "/news/manage/new", ready: { uk: "Заголовок", en: "Title" } },
        { name: "chats", wide: true, path: `/chats/${ids.chatId}`, ready: { uk: "Дякую", en: "Дякую" } },
        { name: "requests-new", path: "/requests/new", ready: { uk: "Нове звернення", en: "New request" } },
        { name: "requests-admin", wide: true, path: "/admin/requests", ready: { uk: "Звернення до підтримки", en: "Support requests" } },
        {
            name: "notifications-panel",
            path: "/",
            ready: { uk: "Головна", en: "Home" },
            before: async (page, language) => {
                await page.evaluate(
                    `document.querySelector('button[aria-label^="${language === "uk" ? "Сповіщення" : "Notifications"}"]')?.click()`,
                );
                await page.settle();
            },
            crop: "[popover]:popover-open",
        },
        { name: "notifications-page", path: "/notifications", ready: { uk: "Сповіщення", en: "Notifications" } },
        { name: "structure", path: "/structure", ready: { uk: "Структура", en: "Structure" } },
        { name: "structure-unit", wide: true, path: `/structure/${ids.unitId}`, ready: { uk: "Працівники", en: "Employees" } },
        { name: "profile", path: "/profile", ready: { uk: "Мій профіль", en: "My profile" } },
        { name: "profile-security", path: "/profile/security", ready: { uk: "Безпека", en: "Security" } },
        { name: "admin", height: 1000, path: "/admin", ready: { uk: "Адміністрування", en: "Administration" } },
        { name: "admin-users", wide: true, path: "/admin/users", ready: { uk: "Користувачі", en: "Users" } },
        { name: "admin-user-new", path: "/admin/users/new", ready: { uk: "Новий користувач", en: "New user" } },
        { name: "admin-user-edit", path: `/admin/users/${ids.userId}`, ready: { uk: "Посади", en: "Positions" } },
        { name: "admin-import", path: "/admin/users/import", ready: { uk: "Імпорт", en: "Import" } },
        { name: "admin-roles", wide: true, path: "/admin/roles", ready: { uk: "Ролі", en: "Roles" } },
        { name: "admin-role-edit", path: `/admin/roles/${ids.roleId}`, ready: { uk: "Дозволи", en: "Permissions" } },
        { name: "admin-units", wide: true, path: "/admin/units", ready: { uk: "Новий підрозділ", en: "New unit" } },
        { name: "admin-unit-types", wide: true, path: "/admin/unit-types", ready: { uk: "Типи підрозділів", en: "Unit types" } },
        { name: "admin-audit", wide: true, path: "/admin/audit", ready: { uk: "Журнал аудиту", en: "Audit log" } },
        {
            name: "admin-organizations",
            wide: true,
            path: "/admin/organizations",
            ready: { uk: "Відкрийте організацію", en: "Open an organization" },
        },
        {
            name: "admin-organization",
            path: `/admin/organizations/${ids.organizationCode}`,
            ready: { uk: "Останні події", en: "Latest events" },
        },
        { name: "organization-bar", path: "/", ready: { uk: "Усі організації", en: "All organizations" }, crop: "#main > div > section" },
    ];
}

/**
 * The pages of a person who wrote to the support: a handler sees more of a request than its author.
 * @param ticketId The person's request.
 * @returns The list.
 */
function authorShots(ticketId) {
    return [
        { name: "requests-list", wide: true, path: "/requests", ready: { uk: "Підтримка", en: "Support" } },
        { name: "requests-card", height: 1160, path: `/requests/${ticketId}`, ready: { uk: "Опис звернення", en: "Description" } },
    ];
}

/**
 * The pages of a visitor: the sign-in and the activation.
 */
const visitorShots = [
    { name: "login", path: "/account/login", ready: { uk: "Вхід до кабінету", en: "Sign in" }, crop: visitorForm, margin: 32 },
    { name: "activation", path: "/account/activate", ready: { uk: "Активація", en: "activation" }, crop: visitorForm, margin: 32 },
];

/**
 * Takes the screenshots of one language.
 * @param page The page.
 * @param language "uk" or "en".
 * @param list The screenshots.
 * @returns The names that failed.
 */
async function takeAll(page, language, list) {
    const failed = [];
    for (const shot of list) {
        if (only.size > 0 && !only.has(shot.name)) {
            continue;
        }

        try {
            await page.resize(shot.wide ? wideWidth : width, shot.height);
            await page.open(shot.path, shot.ready[language]);
            await shot.before?.(page, language);
            const file = join(output, language, `${shot.name}.webp`);
            sizes.set(`${language}/${shot.name}`, await page.capture(file, shot.crop === undefined ? pageArea : shot.crop, shot.margin));
            console.log(`  ${language}/${shot.name}`);
        } catch (error) {
            failed.push(`${language}/${shot.name}: ${error.message}`);
            await page.evaluate(`document.querySelector("dialog[open]")?.close()`).catch(() => undefined);
        }
    }

    return failed;
}

/**
 * Reads the sizes the manifest holds.
 * @returns {Record<string, number[]>} The sizes by screenshot; none when there is no manifest yet.
 */
function savedSizes() {
    try {
        return JSON.parse(readFileSync(sizesFile, "utf8"));
    } catch (error) {
        if (error?.code === "ENOENT") {
            return {};
        }

        throw error;
    }
}

/**
 * Writes the sizes of the new screenshots into the manifest, sorted; those of the others stay.
 */
function saveSizes() {
    const all = { ...savedSizes(), ...Object.fromEntries(sizes) };
    const lines = Object.keys(all)
        .sort()
        .map((key) => `  ${JSON.stringify(key)}: [${all[key].join(", ")}]`);
    writeHeld(sizesFile, `{\n${lines.join(",\n")}\n}\n`);
}

/**
 * Writes a file another program may hold for a moment (a build that watches the sources, a scanner): tried again for a
 * few seconds instead of losing a picture that is already taken, or the sizes of them all.
 * @param {string} file The file.
 * @param {string | Buffer} content What to write.
 */
function writeHeld(file, content) {
    for (let attempt = 1; ; attempt++) {
        try {
            writeFileSync(file, content);
            return;
        } catch (error) {
            if (attempt === 10 || !["UNKNOWN", "EBUSY", "EPERM", "EACCES"].includes(error?.code)) {
                throw error;
            }

            Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, 500);
        }
    }
}

/**
 * Takes every screenshot.
 * @returns A promise resolved when done.
 */
async function main() {
    const profile = mkdtempSync(join(tmpdir(), "odc-shots-"));
    const port = 9333;
    const browser = spawn(
        browserPath(),
        [
            "--headless=new",
            `--remote-debugging-port=${port}`,
            `--user-data-dir=${profile}`,
            "--ignore-certificate-errors",
            "--no-first-run",
            "--no-default-browser-check",
            "--hide-scrollbars",
            `--window-size=${width},${height}`,
            "about:blank",
        ],
        { stdio: "ignore" },
    );

    const exited = new Promise((resolve) => browser.once("exit", resolve));
    const failed = [];
    let socket;
    try {
        let version;
        for (let attempt = 0; attempt < 50 && !version; attempt++) {
            await sleep(200);
            version = await fetch(`http://127.0.0.1:${port}/json/version`)
                .then((r) => r.json())
                .catch(() => undefined);
        }

        socket = await connect(version.webSocketDebuggerUrl);
        const { targetId } = await socket.send("Target.createTarget", { url: "about:blank" });
        const { sessionId } = await socket.send("Target.attachToTarget", { targetId, flatten: true });
        const page = new Page(socket, sessionId);
        await page.send("Page.enable");
        await page.send("Runtime.enable");
        await page.resize(width);
        await page.send("Emulation.setEmulatedMedia", {
            features: [
                { name: "prefers-color-scheme", value: "light" },
                { name: "prefers-reduced-motion", value: "reduce" },
            ],
        });

        // A visitor first, then the signed-in pages, in both languages (a visitor's language is a cookie, set by the POST;
        // the PUT is a signed-in person's, who keeps the language in the profile).
        await page.open("/account/login", "КОД");
        await page.evaluate(`localStorage.setItem("odc-theme", "light")`);
        for (const language of ["uk", "en"]) {
            await page.api("POST", "/api/v1/auth/language", { language });
            failed.push(...(await takeAll(page, language, visitorShots)));
        }

        await page.api("POST", "/api/v1/auth/language", { language: "uk" });

        await signIn(page);
        const me = (await page.api("GET", "/api/v1/auth/context")).user;
        const list = me.permissions.includes("administration.all")
            ? shots(await prepare(page, me))
            : authorShots((await page.api("GET", "/api/v1/tickets/mine?page=1&pageSize=5")).items[0]?.id);
        for (const language of ["uk", "en"]) {
            await page.api("PUT", "/api/v1/auth/language", { language });
            failed.push(...(await takeAll(page, language, list)));
        }

        await page.api("PUT", "/api/v1/auth/language", { language: "uk" });
        saveSizes();
    } finally {
        // Asked to close, the browser ends all its processes: stopping the first one alone leaves the others running, with
        // the profile's files open and the port taken for the next run.
        await socket?.send("Browser.close").catch(() => undefined);
        socket?.close();
        await Promise.race([exited, sleep(10_000)]);
        browser.kill();
        try {
            rmSync(profile, { recursive: true, force: true, maxRetries: 10, retryDelay: 200 });
        } catch (error) {
            console.warn(`The browser still holds ${profile}: delete it later (${error.code}).`);
        }
    }

    if (failed.length > 0) {
        console.error(`Failed:\n${failed.join("\n")}`);
        process.exitCode = 1;
    }
}

await main();
