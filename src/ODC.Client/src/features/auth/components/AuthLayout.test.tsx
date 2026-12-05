import { screen, waitFor } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makeAuthContext } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { AuthLayout } from "./AuthLayout";

/**
 * Renders the sign-in layout around a form.
 * @returns The page.
 */
function renderLayout() {
    return renderPage(<AuthLayout />, {
        path: "/account",
        url: "/account/login",
        user: null,
        routes: [{ path: "/account", element: <AuthLayout />, children: [{ path: "login", element: <p>Форма входу</p> }] }],
    });
}

describe("AuthLayout", () => {
    it("shows the product beside the form with the language and the theme at hand", () => {
        renderLayout();

        expect(screen.getByText("Форма входу")).toBeInTheDocument();
        expect(screen.getByRole("main")).toHaveTextContent("КОД");
        expect(screen.getByRole("button", { name: "English" })).toHaveAttribute("lang", "en");
        expect(screen.queryByRole("button", { name: "Українська" })).not.toBeInTheDocument();
        expect(screen.getAllByRole("button").length).toBeGreaterThan(1);
    });

    it("saves the chosen language and loads the start context again", async () => {
        const saved = mockApi("put", "/api/v1/auth/language", 204);
        const reloaded = mockApi("get", "/api/v1/auth/context", makeAuthContext(null));
        const page = renderLayout();

        await page.user.click(screen.getByRole("button", { name: "English" }));

        await waitFor(() => expect(reloaded).toHaveLength(1));
        expect(saved[0]?.body).toEqual({ language: "en" });
        expect(saved[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
        await waitFor(() => expect(screen.getByRole("button", { name: "English" })).toBeEnabled());
    });

    it("says when the language could not be changed", async () => {
        mockApi("put", "/api/v1/auth/language", problem(400, "validation", "Мову не підтримано."));
        const page = renderLayout();

        await page.user.click(screen.getByRole("button", { name: "English" }));

        expect(await screen.findByText("Мову не підтримано.")).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "English" })).toBeEnabled();
    });
});
