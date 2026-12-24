import { screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { UnsubscribePage } from "./UnsubscribePage";

/**
 * Renders the page of a link for a visitor.
 * @param url The address.
 * @returns The rendered page.
 */
function renderLink(url = "/unsubscribe#token=link-token") {
    return renderPage(<UnsubscribePage />, { path: "/unsubscribe", url, user: null });
}

describe("UnsubscribePage", () => {
    it("stops nothing before the button is pressed", async () => {
        const calls = mockApi("post", "/api/v1/notifications/unsubscribe", { category: "Chats" });
        const { user } = renderLink();

        const button = await screen.findByRole("button", { name: "Вимкнути листи" });
        expect(calls).toHaveLength(0);
        await user.click(button);

        expect(await screen.findByRole("heading", { name: "Листи вимкнено" })).toBeInTheDocument();
        expect(screen.getByText(/«Чати»/)).toBeInTheDocument();
        expect(calls).toHaveLength(1);
        expect(calls[0]?.query.get("Token")).toBe("link-token");
        expect(screen.getByRole("link", { name: "Налаштування сповіщень" })).toHaveAttribute("href", "/profile/notifications");
    });

    it("says that every e-mail is stopped", async () => {
        mockApi("post", "/api/v1/notifications/unsubscribe", { category: null });
        const { user } = renderLink();

        await user.click(await screen.findByRole("button", { name: "Вимкнути листи" }));

        expect(await screen.findByText(/^Листи про сповіщення більше не надходитимуть/)).toBeInTheDocument();
    });

    it("shows why a link is refused", async () => {
        mockApi("post", "/api/v1/notifications/unsubscribe", problem(400, "unsubscribe_invalid", "Посилання не дійсне."));
        const { user } = renderLink();

        await user.click(await screen.findByRole("button", { name: "Вимкнути листи" }));

        expect(await screen.findByRole("alert")).toHaveTextContent("Посилання не дійсне.");
        expect(screen.getByRole("button", { name: "Вимкнути листи" })).toBeEnabled();
    });

    it("tells an address without a token from a link", async () => {
        renderLink("/unsubscribe");

        expect(await screen.findByRole("heading", { name: "Посилання неповне" })).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Вимкнути листи" })).not.toBeInTheDocument();
    });
});
