import { screen, waitFor, within } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { forgetPasskeys, mockPasskeys } from "@/test/passkeys";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { PasskeysCard } from "./PasskeysCard";

/** The passkeys of the tests. */
const passkeys: Schemas["PasskeyDto"][] = [
    { id: "p-1", name: "Робочий ноутбук", isSynced: false, createdAt: "2026-12-01T08:00:00Z", lastUsedAt: null },
    { id: "p-2", name: "Телефон", isSynced: true, createdAt: "2026-12-02T08:00:00Z", lastUsedAt: "2026-12-10T08:00:00Z" },
];

/**
 * Renders the card.
 * @param list The passkeys of the account.
 * @returns The rendered page.
 */
function renderCard(list: readonly Schemas["PasskeyDto"][] = passkeys) {
    mockApi("get", "/api/v1/profile/passkeys", [...list]);
    return renderPage(<PasskeysCard twoFactorEnabled />, { path: "/profile/security" });
}

afterEach(forgetPasskeys);

describe("PasskeysCard", () => {
    it("lists the passkeys and says when the browser cannot add one", async () => {
        renderCard();

        expect(await screen.findByText("Робочий ноутбук")).toBeInTheDocument();
        expect(screen.getByText(/Ще не використовувався/)).toBeInTheDocument();
        expect(screen.getByText("Синхронізується")).toBeInTheDocument();
        expect(screen.getByText(/Цей браузер не підтримує/)).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Додати ключ" })).not.toBeInTheDocument();
    });

    it("adds a passkey after the name and the code", async () => {
        const { create } = mockPasskeys();
        const options = mockApi("post", "/api/v1/profile/passkeys/options", {
            options: JSON.stringify({ challenge: "AQ", user: { id: "AQ", name: "a", displayName: "a" } }),
        });
        const added = mockApi("post", "/api/v1/profile/passkeys");
        const { user } = renderCard([]);

        await user.click(await screen.findByRole("button", { name: "Додати ключ" }));
        expect(await screen.findByText("Назвіть ключ, щоб потім упізнати його в списку.")).toBeInTheDocument();
        await user.type(screen.getByLabelText("Назва нового ключа"), " Телефон ");
        await user.click(screen.getByRole("button", { name: "Додати ключ" }));
        expect(await screen.findByText("Введіть 6 цифр із застосунку-автентифікатора.")).toBeInTheDocument();
        expect(options).toHaveLength(0);

        await user.type(screen.getByRole("textbox", { name: "Код із застосунку-автентифікатора" }), "654321");
        await user.click(screen.getByRole("button", { name: "Додати ключ" }));

        expect(await screen.findByText("Ключ доступу додано")).toBeInTheDocument();
        expect(options[0]?.body).toEqual({ code: "654321" });
        expect(create).toHaveBeenCalledOnce();
        expect(added[0]?.body).toMatchObject({ name: "Телефон" });
        expect(added[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
    });

    it.each([
        ["NotAllowedError", /Ключ доступу не створено/],
        ["InvalidStateError", /вже є ключ доступу/],
    ])("explains the browser's %s and adds nothing", async (name, text) => {
        mockPasskeys({ create: () => Promise.reject(new DOMException("", name)) });
        mockApi("post", "/api/v1/profile/passkeys/options", {
            options: JSON.stringify({ challenge: "AQ", user: { id: "AQ", name: "a", displayName: "a" } }),
        });
        const added = mockApi("post", "/api/v1/profile/passkeys");
        const { user } = renderCard([]);

        await user.type(await screen.findByLabelText("Назва нового ключа"), "Телефон");
        await user.type(screen.getByRole("textbox", { name: "Код із застосунку-автентифікатора" }), "654321");
        await user.click(screen.getByRole("button", { name: "Додати ключ" }));

        expect(await screen.findByText(text)).toBeInTheDocument();
        expect(added).toHaveLength(0);
        expect(screen.getByRole("textbox", { name: "Код із застосунку-автентифікатора" })).toHaveValue("");
    });

    it("removes a passkey after a confirmation", async () => {
        const removed = mockApi("delete", "/api/v1/profile/passkeys/{id}");
        const { user } = renderCard();

        await user.click(await screen.findByRole("button", { name: "Видалити ключ «Телефон»" }));
        const dialog = (await screen.findByRole("heading", { name: "Видалити ключ «Телефон»?" })).closest("dialog") as HTMLElement;
        await user.click(within(dialog).getByRole("button", { name: "Видалити ключ" }));

        await waitFor(() => expect(removed).toHaveLength(1));
        expect(removed[0]?.path).toBe("/api/v1/profile/passkeys/p-2");
        expect(await screen.findByText("Ключ доступу видалено")).toBeInTheDocument();
    });

    it("shows the server's refusal of a code", async () => {
        mockPasskeys();
        mockApi("post", "/api/v1/profile/passkeys/options", () => problem(400, "validation", "Код неправильний."));
        const { user } = renderCard([]);

        await user.type(await screen.findByLabelText("Назва нового ключа"), "Телефон");
        await user.type(screen.getByRole("textbox", { name: "Код із застосунку-автентифікатора" }), "000000");
        await user.click(screen.getByRole("button", { name: "Додати ключ" }));

        expect(await screen.findByText("Код неправильний.")).toBeInTheDocument();
    });
});
