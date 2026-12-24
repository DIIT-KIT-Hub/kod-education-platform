// Takes the screenshots of the manual from the isolated server of the end-to-end tests, in one command:
//
//   pnpm build && pnpm e2e:server          (one terminal; the client it serves is the one pictured)
//   node scripts/help-demo.mjs [name …]    (another terminal; names limit the run to some screenshots)
//
// It activates the platform administrator like the tests do, fills the cabinet with what the pictures need from several
// people (news with a discussion, documents, a chat, requests, notifications, portraits; once per database) and runs
// `help-screenshots.mjs` as the administrator and as the author of a request. It never signs in anywhere but the tests'
// server and prints no credentials.
import { spawnSync } from "node:child_process";
import { registerHooks } from "node:module";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { chromium } from "@playwright/test";

// The support of the tests is TypeScript without file extensions in its imports, as Playwright loads it.
registerHooks({
    resolve(specifier, context, next) {
        const inSupport = context.parentURL?.includes("/e2e/support/") && specifier.startsWith("./") && !specifier.endsWith(".ts");
        return next(inSupport ? `${specifier}.ts` : specifier, context);
    },
});
const { accounts, callApi, passwordOf, readAccount, signIn } = await import("../e2e/support/accounts.ts");
const { baseUrl } = await import("../e2e/support/environment.ts");
const { default: globalSetup } = await import("../e2e/support/global-setup.ts");

/** The draft beside the seeded news, which are all published. */
const draft = {
    title: "Як захистити файл ключа",
    summary: "Короткі поради для тих, хто підписує документи.",
    body: "<p>Зберігайте файл ключа на своєму носії та не пересилайте його.</p>",
    category: "security",
    isPinned: false,
    publish: false,
    removeCover: false,
    allowComments: true,
};

/** The document only this script creates: its presence says that an earlier run filled the cabinet. */
const markedDocument = "Договір про надання послуг зв'язку";

/** The portraits: drawn faces of nobody, by account (background, hair and clothes). */
const portraits = {
    [accounts.admin]: ["#cdd9f1", "#3a2a22", "#2f3e5c"],
    [accounts.deputy]: ["#f1dccd", "#7a4a2a", "#7b3f4a"],
    [accounts.engineer]: ["#d3ead9", "#1f1f24", "#3d6b52"],
};

/**
 * Fails with the answer of the server when a request was refused.
 * @param answer The answer of `callApi`.
 * @param what What was asked for.
 * @returns The body.
 */
function accepted(answer, what) {
    if (answer.status >= 300) {
        throw new Error(`${what}: ${answer.status} ${JSON.stringify(answer.body)}`);
    }

    return answer.body;
}

/**
 * Draws a portrait and makes it the photo of the signed-in person.
 * @param context The browser context of the person.
 * @param colors The colours of the background, the hair and the clothes.
 */
async function setPortrait(context, [background, hair, clothes]) {
    const page = await context.newPage();
    await page.setViewportSize({ width: 512, height: 512 });
    await page.setContent(
        `<body style="margin:0"><svg viewBox="0 0 100 100" width="512" height="512" xmlns="http://www.w3.org/2000/svg">
            <rect width="100" height="100" fill="${background}"/><path d="M14 100c2-22 16-30 36-30s34 8 36 30z" fill="${clothes}"/>
            <path d="M42 58h16v14a8 8 0 0 1-16 0z" fill="#e3b08d"/><ellipse cx="50" cy="44" rx="17" ry="20" fill="#f0c3a1"/>
            <path d="M31 44c-3-22 8-29 20-29s22 8 18 28c-2-9-6-13-12-15-8 3-17 2-22 4-2 3-3 7-4 12z" fill="${hair}"/>
            <circle cx="43.5" cy="45" r="1.6" fill="#2b2320"/><circle cx="56.5" cy="45" r="1.6" fill="#2b2320"/>
            <path d="M44 54c3 3 9 3 12 0" fill="none" stroke="#a8604c" stroke-width="1.6" stroke-linecap="round"/></svg></body>`,
    );
    const buffer = await page.screenshot({ type: "png" });
    await page.close();
    const file = { name: "portrait.png", mimeType: "image/png", buffer };
    accepted(await callApi(context.request, "PUT", "/api/v1/profile/photo", undefined, { file }), "The portrait");
}

/**
 * Creates a document of the signed-in person with one signer.
 * @param request The request context of the author.
 * @param title The title.
 * @param typeId The type of the document (a built-in one: its identifier is the same in every organization).
 * @param signerId The signer, or null for a draft without a route.
 */
async function createDocument(request, title, typeId, signerId) {
    const units = accepted(await callApi(request, "GET", "/api/v1/documents/author-units"), "The units");
    const pdf =
        "%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj 2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj 3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF";
    const form = {
        Title: title,
        TypeId: typeId,
        OrganizationUnitId: units[0].id,
        Submit: String(signerId !== null),
        File: { name: "document.pdf", mimeType: "application/pdf", buffer: Buffer.from(pdf) },
        ...(signerId ? { "Stages[0].Participants[0].UserId": signerId, "Stages[0].Participants[0].Role": "Sign" } : {}),
    };
    accepted(await callApi(request, "POST", "/api/v1/documents", undefined, form), title);
}

/**
 * Fills the cabinet with what the screenshots show, unless an earlier run did.
 * @param browser The browser.
 */
async function fill(browser) {
    const open = async (email) => {
        const context = await browser.newContext({ baseURL: baseUrl, ignoreHTTPSErrors: true });
        await signIn(context, email);
        return context;
    };

    const admin = await open(accounts.admin);
    const search = `/api/v1/documents?scope=Accessible&page=1&pageSize=5&search=${encodeURIComponent(markedDocument)}`;
    if (accepted(await callApi(admin.request, "GET", search), "The documents").items.length > 0) {
        await admin.close();
        return;
    }

    const me = (await (await admin.request.get("/api/v1/auth/context")).json()).user;
    const deputy = await open(accounts.deputy);
    const engineer = await open(accounts.engineer);
    await setPortrait(admin, portraits[accounts.admin]);
    await setPortrait(deputy, portraits[accounts.deputy]);
    await setPortrait(engineer, portraits[accounts.engineer]);

    const seeded = accepted(await callApi(admin.request, "GET", "/api/v1/news?page=1&pageSize=5"), "The news");
    accepted(await callApi(admin.request, "POST", "/api/v1/news", draft), draft.title);

    const address = `/api/v1/news/${seeded.items[0].id}`;
    const comments = `${address}/comments`;
    const own = accepted(
        await callApi(admin.request, "POST", comments, { body: "Запитання щодо кабінету пишіть тут або в підтримку.", parentId: null }),
        "A comment",
    );
    accepted(
        await callApi(deputy.request, "POST", comments, { body: "Дякую! Чи можна підписати документ із телефона?", parentId: own.id }),
        "A reply",
    );
    accepted(
        await callApi(engineer.request, "POST", comments, { body: "Перший наказ підписали за пів години.", parentId: null }),
        "A comment",
    );
    accepted(await callApi(engineer.request, "POST", `${address}/reactions/Like`), "A reaction");

    await createDocument(deputy.request, markedDocument, "d0c70000-0000-7000-8000-000000000007", me.id);
    await createDocument(admin.request, "Про проведення інвентаризації", "d0c70000-0000-7000-8000-000000000001", null);

    const chat = accepted(await callApi(deputy.request, "POST", "/api/v1/chats/direct", { userId: me.id }), "The chat");
    accepted(
        await callApi(deputy.request, "POST", `/api/v1/chats/${chat.id}/messages`, undefined, {
            ClientId: crypto.randomUUID(),
            Body: "<p>Надіслала Вам договір на підпис.</p>",
        }),
        "A message",
    );
    const ticket = accepted(
        await callApi(engineer.request, "POST", "/api/v1/tickets", undefined, {
            Category: "Bug",
            Priority: "High",
            Subject: "Не відкривається файл документа",
            Description: "Після натискання «Завантажити» нічого не відбувається.",
        }),
        "A request",
    );
    accepted(
        await callApi(admin.request, "POST", `/api/v1/tickets/${ticket.id}/messages`, undefined, {
            Body: "Дякуємо! Уточніть, будь ласка, у якому браузері це сталося.",
        }),
        "The answer of the support",
    );
    await Promise.all([admin.close(), deputy.close(), engineer.close()]);
}

await globalSetup();
const browser = await chromium.launch({ channel: process.platform === "win32" ? "msedge" : undefined });
try {
    await fill(browser);
} finally {
    await browser.close();
}

const names = process.argv.slice(2);
for (const email of [accounts.admin, accounts.engineer]) {
    const { status } = spawnSync(process.execPath, [join(dirname(fileURLToPath(import.meta.url)), "help-screenshots.mjs"), ...names], {
        stdio: "inherit",
        env: {
            ...process.env,
            ODC_URL: baseUrl,
            ODC_EMAIL: email,
            ODC_PASSWORD: passwordOf(email),
            ODC_TOTP_KEY: readAccount(email).authenticatorKey,
        },
    });
    process.exitCode ||= status ?? 1;
}
