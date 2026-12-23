import { i18n } from "@lingui/core";
import { I18nProvider } from "@lingui/react";
import { QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router";
import { describe, expect, it } from "vitest";
import { createTestQueryClient } from "@/test/render";
import { makeAuthContext, makeUser } from "@/test/factories";
import { authContextQuery, SignedInUserContext, useCurrentUser } from "@/shared/session/session";
import { mockApi } from "@/test/server";
import { SignedInOutlet } from "./SignedInOutlet";

/**
 * A page that needs the signed-in user.
 * @returns The user's name.
 */
function Page() {
    return <p>{useCurrentUser().fullName}</p>;
}

describe("SignedInOutlet", () => {
    it("unmounts the signed-in pages when the sign-in ends instead of letting them throw", async () => {
        mockApi("get", "/api/v1/auth/session", { secondsLeft: 3600, canExtend: true });
        const queryClient = createTestQueryClient();
        queryClient.setQueryData(authContextQuery.queryKey, makeAuthContext(makeUser({ fullName: "Олена Коваль" })));
        const router = createMemoryRouter([{ Component: SignedInOutlet, children: [{ path: "/", Component: Page }] }]);
        render(
            <I18nProvider i18n={i18n}>
                <QueryClientProvider client={queryClient}>
                    <RouterProvider router={router} />
                </QueryClientProvider>
            </I18nProvider>,
        );
        expect(await screen.findByText("Олена Коваль")).toBeInTheDocument();

        // The auth context read again after the sign-out, before the router leaves for the sign-in page.
        queryClient.setQueryData(authContextQuery.queryKey, makeAuthContext(null));

        await waitFor(() => expect(screen.queryByText("Олена Коваль")).not.toBeInTheDocument());
    });

    it("gives a page that renders on its own after the sign-in ended the user the outlet last rendered it for", () => {
        const queryClient = createTestQueryClient();
        queryClient.setQueryData(authContextQuery.queryKey, makeAuthContext(null));
        render(
            <QueryClientProvider client={queryClient}>
                <SignedInUserContext value={makeUser({ fullName: "Олена Коваль" })}>
                    <Page />
                </SignedInUserContext>
            </QueryClientProvider>,
        );

        expect(screen.getByText("Олена Коваль")).toBeInTheDocument();
    });
});
