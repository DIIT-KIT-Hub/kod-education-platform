import { screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { renderPage } from "@/test/render";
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
    it("shows the product beside the form; the language and the theme are chosen in the profile", () => {
        renderLayout();

        expect(screen.getByText("Форма входу")).toBeInTheDocument();
        expect(screen.getByRole("main")).toHaveTextContent("КОД");
        expect(screen.queryByRole("button")).not.toBeInTheDocument();
    });
});
