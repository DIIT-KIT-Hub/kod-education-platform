import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { SignInLinksCard } from "./SignInLinksCard";

describe("SignInLinksCard", () => {
    it("shows nothing to a person no provider signs in", async () => {
        const calls = mockApi("get", "/api/v1/profile/sign-in-links", []);
        renderPage(<SignInLinksCard />, { path: "/profile/security" });

        await waitFor(() => expect(calls).toHaveLength(1));
        expect(screen.queryByText("Вхід через організацію")).not.toBeInTheDocument();
    });

    it("detaches a provider after a confirmation and takes the card away", async () => {
        const links = [{ provider: "p-1", name: "Компанія", isDirectory: false }];
        mockApi("get", "/api/v1/profile/sign-in-links", () => Response.json(links));
        const calls = mockApi("delete", "/api/v1/profile/sign-in-links/{provider}", () => {
            links.length = 0;
            return new Response(null, { status: 204 });
        });
        const { user } = renderPage(<SignInLinksCard />, { path: "/profile/security" });

        await user.click(await screen.findByRole("button", { name: "Від'єднати «Компанія»" }));
        const dialog = (await screen.findByRole("heading", { name: "Від'єднати вхід через «Компанія»?" })).closest("dialog") as HTMLElement;
        await user.click(within(dialog).getByRole("button", { name: "Від'єднати" }));

        await waitFor(() => expect(screen.queryByText("Вхід через організацію")).not.toBeInTheDocument());
        expect(calls[0]?.path).toBe("/api/v1/profile/sign-in-links/p-1");
    });
});
