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
    it("shows the product beside the form and offers the other language; the theme is chosen in the profile", () => {
        renderLayout();

        expect(screen.getByText("Форма входу")).toBeInTheDocument();
        expect(screen.getByRole("main")).toHaveTextContent("КОД");
        expect(screen.getAllByRole("button")).toEqual([screen.getByRole("button", { name: "English" })]);
    });
});
