import { I18nProvider } from "@lingui/react";
import { QueryClientProvider } from "@tanstack/react-query";
import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { RouterProvider } from "react-router";
import { z } from "zod";
import { signInAfterExpiry } from "@/app/router/guards";
import { router } from "@/app/router/router";
import { queryClient } from "@/app/providers/queryClient";
import { onUnauthorized } from "@/shared/api/client";
import { organizationBase } from "@/shared/api/organization";
import { activateLocale, i18n } from "@/shared/i18n/i18n";
import { watchNewBuild } from "@/shared/lib/newBuild";
import { watchQuietFocus } from "@/shared/lib/quietFocus";
import { watchIdentity } from "@/shared/session/identity";
import { endedSignInHandler } from "@/shared/session/signedOut";

// Zod probes `new Function` to compile faster parsers; the CSP forbids eval, so every form would report a violation.
z.config({ jitless: true });

// A field that takes the focus by itself shows the caret alone.
watchQuietFocus();

// The source language first, so even a failed start shows translated texts; the start context then switches to the
// user's language before the first page renders.
await activateLocale("uk");

/**
 * The sign-in page that leads back to the page in sight. The router's location carries the organization's prefix, which the
 * router adds again: signInAfterExpiry leaves it out.
 * @returns The address inside the application.
 */
const signInAddress = () => signInAfterExpiry(router.state.location, organizationBase);

// The sign-in ended while the application was open.
onUnauthorized(endedSignInHandler({ queryClient, signInAddress, goTo: (address) => router.navigate(address, { replace: true }) }));

// Another tab signed out, or somebody else signed in there: the application is loaded anew for whoever is signed in now.
watchIdentity(queryClient, (userId) => {
    if (userId === null) {
        window.location.replace(`${organizationBase}/account/login`);
    } else {
        window.location.reload();
    }
});

// A newer build took the files of this page away: it loads anew, once the server answers.
watchNewBuild(() => window.location.reload());

const container = document.getElementById("root");
if (!container) {
    throw new Error("The page has no #root element.");
}

createRoot(container).render(
    <StrictMode>
        <I18nProvider i18n={i18n}>
            <QueryClientProvider client={queryClient}>
                <RouterProvider router={router} />
            </QueryClientProvider>
        </I18nProvider>
    </StrictMode>,
);
