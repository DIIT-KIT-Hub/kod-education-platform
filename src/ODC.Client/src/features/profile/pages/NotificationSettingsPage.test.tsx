import { screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { readBrowserPush } from "@/shared/push/browserPush";
import { turnPushOff, turnPushOn } from "@/shared/push/pushDevice";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { json, mockApi, problem } from "@/test/server";
import { NotificationSettingsPage } from "./NotificationSettingsPage";

vi.mock("@/shared/push/browserPush", () => ({ readBrowserPush: vi.fn() }));
vi.mock("@/shared/push/pushDevice", () => ({ turnPushOn: vi.fn(), turnPushOff: vi.fn() }));

beforeEach(() => {
    vi.mocked(readBrowserPush).mockReset().mockResolvedValue({ support: "unsupported", permission: "default", fingerprint: null });
    vi.mocked(turnPushOn).mockReset().mockResolvedValue("granted");
    vi.mocked(turnPushOff).mockReset().mockResolvedValue(undefined);
});

/**
 * Mocks what the server says of the browsers and of Telegram.
 * @param devices The person's browsers.
 * @param telegram The state of Telegram.
 */
function mockChannels(
    devices: readonly Schemas["PushDeviceDto"][] = [],
    telegram: Schemas["TelegramSettingsDto"] = { available: false, botName: null, linkedAt: null },
): void {
    mockApi("get", "/api/v1/notifications/push", { publicKey: "public-key", devices: [...devices] });
    mockApi("get", "/api/v1/notifications/telegram", telegram);
}

/**
 * The settings as the server returns them: the defaults, a proven address and a server that sends e-mails.
 * @param overrides Changed fields.
 * @returns The settings.
 */
function makeSettings(overrides: Partial<Schemas["NotificationSettingsDto"]> = {}): Schemas["NotificationSettingsDto"] {
    return {
        emailEnabled: true,
        digestHour: 9,
        documentsAction: "Immediately",
        documentsProgress: "Digest",
        deals: "Off",
        chats: "Off",
        news: "Off",
        requests: "Immediately",
        exchange: "Immediately",
        emailConfirmed: true,
        emailAvailable: true,
        push: makeChannel(),
        telegram: makeChannel(),
        revision: 1,
        ...overrides,
    };
}

/**
 * A server that keeps the settings: it refuses a choice made on a former revision, as the real one does.
 * @param initial The settings.
 * @returns The saves it was asked for and a way to change the settings as another tab would.
 */
function serveSettings(initial: Schemas["NotificationSettingsDto"]) {
    let current = initial;
    mockApi("get", "/api/v1/notifications/settings", () => json(current));
    const saves = mockApi("put", "/api/v1/notifications/settings", ({ body }) => {
        const { revision, push, telegram, ...emails } = body as Schemas["NotificationSettingsDto"];
        if (revision !== current.revision) {
            return problem(409, "concurrency", "Налаштування сповіщень щойно змінили.");
        }

        current = {
            ...current,
            ...emails,
            push: { ...current.push, ...push },
            telegram: { ...current.telegram, ...telegram },
            revision: revision + 1,
        };
        return new Response(null, { status: 204 });
    });
    return {
        saves,
        changeElsewhere: (changes: Partial<Schemas["NotificationSettingsDto"]>) => {
            current = { ...current, ...changes, revision: current.revision + 1 };
        },
    };
}

/**
 * A channel beside the e-mails with its defaults; the server cannot use it unless a test says so.
 * @param overrides Changed fields.
 * @returns The channel.
 */
function makeChannel(overrides: Partial<Schemas["ChannelSettingsDto"]> = {}): Schemas["ChannelSettingsDto"] {
    return {
        available: false,
        connected: false,
        documentsAction: true,
        documentsProgress: false,
        deals: false,
        chats: false,
        news: false,
        requests: true,
        exchange: true,
        ...overrides,
    };
}

/**
 * A browser that has the notifications.
 * @param overrides Changed fields.
 * @returns The browser.
 */
function makeDevice(overrides: Partial<Schemas["PushDeviceDto"]> = {}): Schemas["PushDeviceDto"] {
    return {
        id: "d-1",
        browser: "Firefox, Linux",
        createdAt: "2026-12-20T08:00:00Z",
        lastSuccessAt: null,
        fingerprint: "other",
        ...overrides,
    };
}

/**
 * Makes this browser one that can show notifications.
 * @param permission What the person answered to the question of the browser.
 */
function allowBrowser(permission: NotificationPermission = "default"): void {
    vi.mocked(readBrowserPush).mockResolvedValue({ support: "supported", permission, fingerprint: null });
}

/**
 * Renders the page.
 * @param settings The settings.
 * @returns The rendered page.
 */
function renderSettings(settings: Schemas["NotificationSettingsDto"] = makeSettings()) {
    mockChannels();
    mockApi("get", "/api/v1/notifications/settings", settings);
    return renderPage(<NotificationSettingsPage />, { path: "/profile/notifications" });
}

describe("NotificationSettingsPage", () => {
    it("shows the choice of every category", async () => {
        renderSettings();

        expect(await screen.findByRole("radio", { name: "Документи, що чекають на Вас: Одразу" })).toBeChecked();
        expect(screen.getByRole("radio", { name: "Перебіг Ваших документів: У зведенні" })).toBeChecked();
        expect(screen.getByRole("radio", { name: "Угоди: Не надсилати" })).toBeChecked();
        expect(screen.getByRole("radio", { name: "Чати: Не надсилати" })).toBeChecked();
        expect(screen.getByRole("radio", { name: "Відповіді в новинах: Не надсилати" })).toBeChecked();
        expect(screen.getByRole("radio", { name: "Звернення до підтримки: Одразу" })).toBeChecked();
        expect(screen.getByRole("combobox", { name: "Година зведення" })).toHaveTextContent("09:00");
        expect(screen.getByRole("button", { name: "Зберегти" })).toBeDisabled();
    });

    it("saves the whole choice and says so", async () => {
        const { user } = renderSettings();
        const { saves } = serveSettings(makeSettings());

        await user.click(await screen.findByRole("radio", { name: "Чати: У зведенні" }));
        await user.click(screen.getByRole("combobox", { name: "Година зведення" }));
        await user.click(within(screen.getByRole("listbox")).getByRole("option", { name: "18:00" }));
        await user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Налаштування сповіщень збережено")).toBeInTheDocument();
        expect(saves.map((call) => call.body)).toEqual([
            {
                emailEnabled: true,
                digestHour: 18,
                documentsAction: "Immediately",
                documentsProgress: "Digest",
                deals: "Off",
                chats: "Digest",
                news: "Off",
                requests: "Immediately",
                exchange: "Immediately",
                revision: 1,
            },
        ]);
        await waitFor(() => expect(screen.getByRole("button", { name: "Зберегти" })).toBeDisabled());
        expect(screen.getByRole("radio", { name: "Чати: У зведенні" })).toBeChecked();

        // The next choice stands on the settings this one made.
        await user.click(screen.getByRole("radio", { name: "Чати: Одразу" }));
        await user.click(screen.getByRole("button", { name: "Зберегти" }));
        await waitFor(() => expect(saves[1]?.body).toMatchObject({ chats: "Immediately", digestHour: 18, revision: 2 }));
    });

    it("shows what another tab saved and lets the person apply their choice on it", async () => {
        const { user } = renderSettings();
        const { saves, changeElsewhere } = serveSettings(makeSettings());
        await user.click(await screen.findByRole("radio", { name: "Чати: У зведенні" }));
        changeElsewhere({ news: "Digest", digestHour: 7 });
        await user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Налаштування змінили в іншій вкладці або на іншому пристрої")).toBeInTheDocument();
        expect(screen.getByText("Чати: У зведенні", { selector: "li" })).toBeInTheDocument();
        expect(screen.getByRole("radio", { name: "Чати: Не надсилати" })).toBeChecked();
        expect(screen.getByRole("radio", { name: "Відповіді в новинах: У зведенні" })).toBeChecked();
        expect(screen.getByRole("combobox", { name: "Година зведення" })).toHaveTextContent("07:00");
        expect(screen.getByRole("button", { name: "Зберегти" })).toBeDisabled();
        expect(saves).toHaveLength(1);

        await user.click(screen.getByRole("button", { name: "Застосувати мій вибір" }));
        expect(await screen.findByText("Налаштування сповіщень збережено")).toBeInTheDocument();
        // Only what the person changed is put on top of the other tab's choice.
        expect(saves[1]?.body).toMatchObject({ chats: "Digest", news: "Digest", digestHour: 7, revision: 2 });
        expect(screen.getByRole("radio", { name: "Чати: У зведенні" })).toBeChecked();
        expect(screen.queryByRole("button", { name: "Застосувати мій вибір" })).not.toBeInTheDocument();
    });

    it("leaves the settings of another tab as they are when the person says so", async () => {
        const { user } = renderSettings();
        const { saves, changeElsewhere } = serveSettings(makeSettings());
        await user.click(await screen.findByRole("radio", { name: "Чати: У зведенні" }));
        changeElsewhere({ chats: "Immediately" });
        await user.click(screen.getByRole("button", { name: "Зберегти" }));
        await user.click(await screen.findByRole("button", { name: "Залишити поточні" }));

        expect(screen.getByRole("radio", { name: "Чати: Одразу" })).toBeChecked();
        expect(screen.queryByRole("button", { name: "Скасувати" })).not.toBeInTheDocument();
        expect(saves).toHaveLength(1);
    });

    it("saves without a question when only another channel changed elsewhere", async () => {
        const { user } = renderSettings();
        const { saves, changeElsewhere } = serveSettings(makeSettings());
        await user.click(await screen.findByRole("radio", { name: "Чати: У зведенні" }));
        changeElsewhere({ telegram: makeChannel({ chats: true }) });
        await user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Налаштування сповіщень збережено")).toBeInTheDocument();
        expect(saves.map((call) => (call.body as { revision: number }).revision)).toEqual([1, 2]);
        expect(screen.queryByRole("button", { name: "Застосувати мій вибір" })).not.toBeInTheDocument();
    });

    it("keeps the choices but blocks them while the e-mails are off", async () => {
        const { user } = renderSettings();

        await user.click(await screen.findByRole("checkbox", { name: /Надсилати листи про сповіщення/ }));

        const choice = screen.getByRole("radio", { name: "Документи, що чекають на Вас: Одразу" });
        expect(choice).toBeDisabled();
        expect(choice).toBeChecked();
        expect(screen.getByRole("combobox", { name: "Година зведення" })).toBeDisabled();
        expect(screen.getByRole("button", { name: "Зберегти" })).toBeEnabled();
    });

    it("gives an unsaved choice up", async () => {
        const { user } = renderSettings();

        await user.click(await screen.findByRole("radio", { name: "Чати: Одразу" }));
        await user.click(screen.getByRole("button", { name: "Скасувати" }));

        expect(screen.getByRole("radio", { name: "Чати: Не надсилати" })).toBeChecked();
        expect(screen.queryByRole("button", { name: "Скасувати" })).not.toBeInTheDocument();
    });

    it("keeps the choice when the save fails", async () => {
        const { user } = renderSettings();
        mockApi("put", "/api/v1/notifications/settings", problem(429, "too_many_requests", "Забагато запитів."));

        await user.click(await screen.findByRole("radio", { name: "Чати: Одразу" }));
        await user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findByText("Забагато запитів.")).toBeInTheDocument();
        expect(screen.getByRole("radio", { name: "Чати: Одразу" })).toBeChecked();
        expect(screen.getByRole("button", { name: "Зберегти" })).toBeEnabled();
    });

    it("leads to the confirmation of an unproven address", async () => {
        renderSettings(makeSettings({ emailConfirmed: false }));

        expect(await screen.findByText("Підтвердьте електронну пошту")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Перейти до профілю" })).toHaveAttribute("href", "/profile");
    });

    it("says when the server sends no e-mails", async () => {
        renderSettings(makeSettings({ emailAvailable: false, emailConfirmed: false }));

        expect(await screen.findByText("Кабінет зараз не надсилає листів")).toBeInTheDocument();
        expect(screen.queryByText("Підтвердьте електронну пошту")).not.toBeInTheDocument();
    });

    it("offers to try again when the settings cannot be read", async () => {
        let isDown = true;
        mockChannels();
        mockApi("get", "/api/v1/notifications/settings", () =>
            isDown ? problem(400, "broken", "Сталася помилка.") : json(makeSettings()),
        );
        const { user } = renderPage(<NotificationSettingsPage />, { path: "/profile/notifications" });

        expect(await screen.findByText("Не вдалося завантажити налаштування")).toBeInTheDocument();
        isDown = false;
        await user.click(screen.getByRole("button", { name: "Спробувати ще раз" }));

        expect(await screen.findByRole("radio", { name: "Чати: Не надсилати" })).toBeChecked();
    });
});

describe("notifications in the browser", () => {
    it("are not offered by a server that does not send them", async () => {
        allowBrowser();
        renderSettings();

        expect(await screen.findByRole("heading", { name: "Листи про сповіщення" })).toBeInTheDocument();
        expect(screen.queryByText("Сповіщення в браузері")).not.toBeInTheDocument();
        expect(screen.queryByText("Сповіщення в Telegram")).not.toBeInTheDocument();
    });

    it("are turned on in this browser with the cabinet's key", async () => {
        allowBrowser();
        const { user } = renderSettings(makeSettings({ push: makeChannel({ available: true }) }));

        await user.click(await screen.findByRole("button", { name: "Увімкнути на цьому пристрої" }));

        expect(await screen.findByText("Сповіщення на цьому пристрої увімкнено")).toBeInTheDocument();
        expect(turnPushOn).toHaveBeenCalledExactlyOnceWith("public-key");
    });

    it.each([
        ["supported", "denied", "Браузер блокує сповіщення кабінету"],
        ["needs-install", "default", "Додайте кабінет на початковий екран"],
        ["unsupported", "default", "Цей браузер не показує сповіщень. Відкрийте кабінет в іншому браузері або оновіть цей."],
    ] as const)("say what stands in the way: %s, %s", async (support, permission, text) => {
        vi.mocked(readBrowserPush).mockResolvedValue({ support, permission, fingerprint: null });
        renderSettings(makeSettings({ push: makeChannel({ available: true }) }));

        expect(await screen.findByText(text)).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Увімкнути на цьому пристрої" })).not.toBeInTheDocument();
    });

    it("are turned off here or on another device", async () => {
        const { user } = renderSettings(makeSettings({ push: makeChannel({ available: true, connected: true }) }));
        vi.mocked(readBrowserPush).mockResolvedValue({ support: "supported", permission: "granted", fingerprint: "here" });
        mockChannels([makeDevice(), makeDevice({ id: "d-2", browser: "Chrome, Windows", fingerprint: "here" })]);
        const removals = mockApi("delete", "/api/v1/notifications/push/{id}");

        await user.click(await screen.findByRole("button", { name: "Вимкнути сповіщення: Firefox, Linux" }));
        await waitFor(() => expect(removals.map((call) => call.path)).toEqual(["/api/v1/notifications/push/d-1"]));
        expect(turnPushOff).not.toHaveBeenCalled();

        await user.click(screen.getByRole("button", { name: "Вимкнути сповіщення: Chrome, Windows" }));
        await waitFor(() => expect(turnPushOff).toHaveBeenCalledExactlyOnceWith("d-2"));
        expect(removals).toHaveLength(1);
        expect(screen.getByText("Цей пристрій")).toBeInTheDocument();
    });

    it("are tried by a test and chosen by kind without touching the e-mails", async () => {
        const { user } = renderSettings(makeSettings({ push: makeChannel({ available: true, connected: true }) }));
        mockChannels([makeDevice()]);
        const tests = mockApi("post", "/api/v1/notifications/push/test", { sent: 1, failed: 0 });
        const { saves } = serveSettings(makeSettings({ push: makeChannel({ available: true, connected: true }) }));

        await user.click(await screen.findByRole("button", { name: "Надіслати пробне сповіщення" }));
        expect(await screen.findByText(/Пробне сповіщення надіслано/)).toBeInTheDocument();
        expect(tests).toHaveLength(1);

        const group = within(screen.getByRole("group", { name: "Про що сповіщати в браузері" }));
        await user.click(group.getByRole("checkbox", { name: "Чати" }));
        await user.click(group.getByRole("checkbox", { name: "Звернення до підтримки" }));

        await waitFor(() => expect(saves).toHaveLength(2));
        expect(saves[1]?.body).toEqual({
            emailEnabled: true,
            digestHour: 9,
            documentsAction: "Immediately",
            documentsProgress: "Digest",
            deals: "Off",
            chats: "Off",
            news: "Off",
            requests: "Immediately",
            exchange: "Immediately",
            push: {
                documentsAction: true,
                documentsProgress: false,
                deals: false,
                chats: true,
                news: false,
                requests: false,
                exchange: true,
            },
            revision: 2,
        });
        expect(group.getByRole("checkbox", { name: "Чати" })).toBeChecked();
    });

    it("are chosen on top of what another tab saved, and the person is told", async () => {
        const settings = makeSettings({ push: makeChannel({ available: true, connected: true }) });
        const { user } = renderSettings(settings);
        mockChannels([makeDevice()]);
        const { saves, changeElsewhere } = serveSettings(settings);
        const group = within(await screen.findByRole("group", { name: "Про що сповіщати в браузері" }));
        changeElsewhere({ push: { ...settings.push, news: true } });
        await user.click(group.getByRole("checkbox", { name: "Чати" }));

        expect(await screen.findByText(/Ваш вибір збережено, решту показано/)).toBeInTheDocument();
        expect(saves[1]?.body).toMatchObject({ push: { chats: true, news: true }, revision: 2 });
        expect(group.getByRole("checkbox", { name: "Чати" })).toBeChecked();
        expect(group.getByRole("checkbox", { name: "Відповіді в новинах" })).toBeChecked();
    });

    it("take a choice back that was not saved", async () => {
        const { user } = renderSettings(makeSettings({ push: makeChannel({ available: true, connected: true }) }));
        mockChannels([makeDevice()]);
        mockApi("put", "/api/v1/notifications/settings", problem(429, "too_many_requests", "Забагато запитів."));

        await user.click(await screen.findByRole("checkbox", { name: "Чати" }));

        expect(await screen.findByText("Забагато запитів.")).toBeInTheDocument();
        expect(screen.getByRole("checkbox", { name: "Чати" })).not.toBeChecked();
    });
});

describe("notifications in Telegram", () => {
    /** A server with a bot. */
    const settings = makeSettings({ telegram: makeChannel({ available: true }) });

    it("say what Telegram learns and give a personal link to the bot", async () => {
        const { user } = renderSettings(settings);
        mockChannels([], { available: true, botName: "odc_example_bot", linkedAt: null });
        const url = "https://t.me/odc_example_bot?start=code";
        mockApi("post", "/api/v1/notifications/telegram/link", { url, expiresAt: new Date(Date.now() + 600_000).toISOString() });

        expect(await screen.findByText(/Повідомлення бота може прочитати сам Telegram/)).toBeInTheDocument();
        await user.click(await screen.findByRole("button", { name: "Підключити Telegram" }));

        const link = await screen.findByRole("link", { name: "Відкрити Telegram" });
        expect(link).toHaveAttribute("href", url);
        expect(link).toHaveAttribute("rel", "noopener noreferrer");
        expect(screen.queryByRole("button", { name: "Підключити Telegram" })).not.toBeInTheDocument();
    });

    it("are disconnected after a confirmation", async () => {
        const { user } = renderSettings(settings);
        mockChannels([], { available: true, botName: "odc_example_bot", linkedAt: "2026-12-20T08:00:00Z" });
        const removals = mockApi("delete", "/api/v1/notifications/telegram/link");

        expect(await screen.findByRole("group", { name: "Про що сповіщати в Telegram" })).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Відключити Telegram" }));
        await user.click(await screen.findByRole("button", { name: "Відключити" }));

        expect(await screen.findByText("Telegram відключено")).toBeInTheDocument();
        expect(removals).toHaveLength(1);
    });
});
