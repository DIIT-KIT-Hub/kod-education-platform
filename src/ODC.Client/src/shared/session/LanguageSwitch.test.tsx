import { screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { activateLocale } from "@/shared/i18n/i18n";
import { makeAuthContext, makeUser, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { LanguageSwitch } from "./LanguageSwitch";

/**
 * Renders the switch on an address with a secret in its fragment.
 * @param user Who is signed in; null for a visitor.
 * @returns The rendered page.
 */
const open = (user: Schemas["CurrentUserResponseDto"] | null) =>
    renderPage(<LanguageSwitch />, { path: "/unsubscribe", url: "/unsubscribe#token=secret", user });

describe("LanguageSwitch", () => {
    afterEach(() => activateLocale("uk"));

    it("remembers a visitor's language in the browser and shows it at once, at the same address", async () => {
        const remembered = mockApi("post", "/api/v1/auth/language");
        mockApi("get", "/api/v1/auth/context", makeAuthContext(null, "en"));
        const { user, router } = open(null);

        const button = screen.getByRole("button", { name: "English" });
        expect(button).toHaveAttribute("lang", "en");
        expect(screen.getByRole("group", { name: "Мова інтерфейсу" })).toContainElement(button);
        await user.click(button);

        const back = await screen.findByRole("button", { name: "Українська" });
        expect(back).toHaveAttribute("lang", "uk");
        // The very button the person pressed: the focus stays on it.
        await waitFor(() => expect(back).toHaveFocus());
        expect(document.documentElement.lang).toBe("en");
        expect(remembered).toHaveLength(1);
        expect(remembered[0]?.body).toEqual({ language: "en" });
        expect(remembered[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
        expect(router.state.location.hash).toBe("#token=secret");
    });

    it("keeps the language of a signed-in person in the profile", async () => {
        const saved = mockApi("put", "/api/v1/auth/language");
        mockApi("get", "/api/v1/auth/context", makeAuthContext(makeUser(), "en"));
        const { user } = open(makeUser());

        await user.click(screen.getByRole("button", { name: "English" }));

        expect(await screen.findByRole("button", { name: "Українська" })).toBeInTheDocument();
        expect(saved[0]?.body).toEqual({ language: "en" });
    });

    it("says why the language did not change and stays as it was", async () => {
        mockApi("post", "/api/v1/auth/language", () => problem(429, "too_many_requests", "Забагато запитів. Спробуйте за хвилину."));
        const { user } = open(null);

        await user.click(screen.getByRole("button", { name: "English" }));

        expect(await screen.findByText(/Забагато запитів/)).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "English" })).toBeEnabled();
        expect(document.documentElement.lang).toBe("uk");
    });
});
