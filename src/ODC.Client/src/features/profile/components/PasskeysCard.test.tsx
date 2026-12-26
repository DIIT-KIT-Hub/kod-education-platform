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

/**
 * Opens the form of a new passkey.
 * @param user The person at the page.
 */
async function openForm(user: ReturnType<typeof renderCard>["user"]) {
    await user.click(await screen.findByRole("button", { name: "Додати ключ доступу" }));
}

afterEach(forgetPasskeys);

describe("PasskeysCard", () => {
    it("lists the passkeys and says when the browser cannot add one", async () => {
        renderCard();

        expect(await screen.findByText("Робочий ноутбук")).toBeInTheDocument();
        expect(screen.getByText(/Ще не використовувався/)).toBeInTheDocument();
        expect(screen.getByText("Синхронізується")).toBeInTheDocument();
        expect(screen.getByText(/Цей браузер не підтримує/)).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Додати ключ доступу" })).not.toBeInTheDocument();
    });

    it("tells of a failed load once: in the card, not in a toast too", async () => {
        mockApi("get", "/api/v1/profile/passkeys", () => problem(400, "validation", "Спробуйте пізніше."));
        renderPage(<PasskeysCard twoFactorEnabled />, { path: "/profile/security" });

        expect(await screen.findByText("Спробуйте пізніше.")).toBeInTheDocument();
        expect(screen.getAllByText("Спробуйте пізніше.")).toHaveLength(1);
    });

    it("opens the form on request and closes it without adding anything", async () => {
        mockPasskeys();
        const { user } = renderCard([]);

        expect(await screen.findByText("Ключів доступу ще немає.")).toBeInTheDocument();
        expect(screen.queryByRole("form", { name: "Новий ключ доступу" })).not.toBeInTheDocument();
        await openForm(user);
        expect(screen.getByRole("form", { name: "Новий ключ доступу" })).toBeInTheDocument();
        expect(screen.getByLabelText("Назва нового ключа")).toHaveFocus();

        await user.click(screen.getByRole("button", { name: "Скасувати" }));
        expect(screen.queryByRole("form", { name: "Новий ключ доступу" })).not.toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Додати ключ доступу" })).toHaveFocus();
    });

    it("adds a passkey after the name and the code", async () => {
        const { create } = mockPasskeys();
        const options = mockApi("post", "/api/v1/profile/passkeys/options", {
            options: JSON.stringify({ challenge: "AQ", user: { id: "AQ", name: "a", displayName: "a" } }),
        });
        const added = mockApi("post", "/api/v1/profile/passkeys");
        const { user } = renderCard([]);

        await openForm(user);
        await user.click(screen.getByRole("button", { name: "Додати ключ доступу" }));
        const name = screen.getByLabelText("Назва нового ключа");
        const code = screen.getByRole("textbox", { name: "Код із застосунку-автентифікатора" });
        expect(await screen.findByText("Назвіть ключ, щоб потім упізнати його в списку.")).toBeInTheDocument();
        expect(screen.getByText("Введіть 6 цифр із застосунку-автентифікатора.")).toBeInTheDocument();
        expect(name).toHaveAttribute("aria-invalid", "true");
        expect(name).toHaveFocus();

        // The error of a field goes as it is corrected, the other one stays.
        await user.type(name, " Телефон ");
        expect(screen.queryByText("Назвіть ключ, щоб потім упізнати його в списку.")).not.toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Додати ключ доступу" }));
        expect(screen.getByText("Введіть 6 цифр із застосунку-автентифікатора.")).toBeInTheDocument();
        expect(code).toHaveFocus();
        expect(options).toHaveLength(0);

        await user.type(code, "654321");
        await user.click(screen.getByRole("button", { name: "Додати ключ доступу" }));

        expect(await screen.findByText("Ключ доступу додано")).toBeInTheDocument();
        expect(screen.queryByRole("form", { name: "Новий ключ доступу" })).not.toBeInTheDocument();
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

        await openForm(user);
        await user.type(screen.getByLabelText("Назва нового ключа"), "Телефон");
        await user.type(screen.getByRole("textbox", { name: "Код із застосунку-автентифікатора" }), "654321");
        await user.click(screen.getByRole("button", { name: "Додати ключ доступу" }));

        expect(await screen.findByText(text)).toBeInTheDocument();
        expect(added).toHaveLength(0);
        const code = screen.getByRole("textbox", { name: "Код із застосунку-автентифікатора" });
        expect(code).toHaveValue("");
        expect(code).toHaveFocus();
    });

    it("removes a passkey after a confirmation", async () => {
        const removed = mockApi("delete", "/api/v1/profile/passkeys/{id}");
        const { user } = renderCard();

        await user.click(await screen.findByRole("button", { name: "Видалити ключ доступу «Телефон»" }));
        const dialog = (await screen.findByRole("heading", { name: "Видалити ключ доступу «Телефон»?" })).closest("dialog") as HTMLElement;
        await user.click(within(dialog).getByRole("button", { name: "Видалити ключ доступу" }));

        await waitFor(() => expect(removed).toHaveLength(1));
        expect(removed[0]?.path).toBe("/api/v1/profile/passkeys/p-2");
        expect(await screen.findByText("Ключ доступу видалено")).toBeInTheDocument();
    });

    it("removes a passkey once the person has confirmed with a code (audit AUTH-04)", async () => {
        let confirmed = false;
        const removed = mockApi("delete", "/api/v1/profile/passkeys/{id}", () =>
            confirmed ? new Response(null, { status: 204 }) : problem(403, "step_up_required", "Підтвердьте, що це Ви."),
        );
        mockApi("post", "/api/v1/auth/step-up", () => {
            confirmed = true;
            return new Response(null, { status: 204 });
        });
        const { user } = renderCard();

        await user.click(await screen.findByRole("button", { name: "Видалити ключ доступу «Телефон»" }));
        const dialog = (await screen.findByRole("heading", { name: "Видалити ключ доступу «Телефон»?" })).closest("dialog") as HTMLElement;
        await user.click(within(dialog).getByRole("button", { name: "Видалити ключ доступу" }));
        await user.type(await screen.findByRole("textbox", { name: "Код із застосунку-автентифікатора" }), "123456");

        expect(await screen.findByText("Ключ доступу видалено")).toBeInTheDocument();
        expect(removed).toHaveLength(2);
    });

    it("shows the server's refusal of a code", async () => {
        mockPasskeys();
        mockApi("post", "/api/v1/profile/passkeys/options", () => problem(400, "validation", "Код неправильний."));
        const { user } = renderCard([]);

        await openForm(user);
        await user.type(screen.getByLabelText("Назва нового ключа"), "Телефон");
        await user.type(screen.getByRole("textbox", { name: "Код із застосунку-автентифікатора" }), "000000");
        await user.click(screen.getByRole("button", { name: "Додати ключ доступу" }));

        expect(await screen.findByText("Код неправильний.")).toBeInTheDocument();
        // The form stays with the name for the next code.
        expect(screen.getByLabelText("Назва нового ключа")).toHaveValue("Телефон");
    });
});
