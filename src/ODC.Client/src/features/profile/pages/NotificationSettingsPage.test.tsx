import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { json, mockApi, problem } from "@/test/server";
import { NotificationSettingsPage } from "./NotificationSettingsPage";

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
        chats: "Off",
        news: "Off",
        requests: "Immediately",
        emailConfirmed: true,
        emailAvailable: true,
        ...overrides,
    };
}

/**
 * Renders the page.
 * @param settings The settings.
 * @returns The rendered page.
 */
function renderSettings(settings: Schemas["NotificationSettingsDto"] = makeSettings()) {
    mockApi("get", "/api/v1/notifications/settings", settings);
    return renderPage(<NotificationSettingsPage />, { path: "/profile/notifications" });
}

describe("NotificationSettingsPage", () => {
    it("shows the choice of every category", async () => {
        renderSettings();

        expect(await screen.findByRole("radio", { name: "Документи, що чекають на Вас: Одразу" })).toBeChecked();
        expect(screen.getByRole("radio", { name: "Перебіг Ваших документів: У зведенні" })).toBeChecked();
        expect(screen.getByRole("radio", { name: "Чати: Не надсилати" })).toBeChecked();
        expect(screen.getByRole("radio", { name: "Відповіді в новинах: Не надсилати" })).toBeChecked();
        expect(screen.getByRole("radio", { name: "Звернення до підтримки: Одразу" })).toBeChecked();
        expect(screen.getByRole("combobox", { name: "Година зведення" })).toHaveTextContent("09:00");
        expect(screen.getByRole("button", { name: "Зберегти" })).toBeDisabled();
    });

    it("saves the whole choice and says so", async () => {
        const { user } = renderSettings();
        const saves = mockApi("put", "/api/v1/notifications/settings");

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
                chats: "Digest",
                news: "Off",
                requests: "Immediately",
            },
        ]);
        await waitFor(() => expect(screen.getByRole("button", { name: "Зберегти" })).toBeDisabled());
        expect(screen.getByRole("radio", { name: "Чати: У зведенні" })).toBeChecked();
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
