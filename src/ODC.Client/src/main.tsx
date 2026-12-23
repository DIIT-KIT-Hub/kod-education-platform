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
import { settleStepUp } from "@/shared/api/stepUp";
import { activateLocale, i18n } from "@/shared/i18n/i18n";
import { disconnectLive } from "@/shared/realtime/live";
import { forgetSignedOut, reloadAuthContext } from "@/shared/session/session";

// Zod probes `new Function` to compile faster parsers; the CSP forbids eval, so every form would report a violation.
z.config({ jitless: true });

// The source language first, so even a failed start shows translated texts; the start context then switches to the
// user's language before the first page renders.
await activateLocale("uk");

/**
 * Whether an ended sign-in is being handled (the parallel requests of a page all answer 401 at once).
 */
let signingOut = false;

// The sign-in ended while the application was open (signed out elsewhere, blocked, expired): the data of that person
// leaves the cache — the next one in this tab must not see it — and the page goes back to the sign-in. The router's
// location carries the organization's prefix, which the router adds again: signInAfterExpiry leaves it out.
onUnauthorized(() => {
    if (signingOut) {
        return;
    }

    signingOut = true;
    settleStepUp(false);
    void disconnectLive();
    const signIn = signInAfterExpiry(router.state.location, organizationBase);
    forgetSignedOut(queryClient);
    void reloadAuthContext(queryClient)
        .then(() => router.navigate(signIn, { replace: true }))
        .finally(() => {
            signingOut = false;
        });
});

/**
 * The key in session storage of the moment the page last reloaded for a newer build.
 */
const reloadedKey = "odc:reloaded-for-build";

// A new build renames its files: a page opened before it fails to load a page chunk it has not loaded yet. Vite reports
// it as "vite:preloadError"; the page reloads once to get the current build (not again within a minute, so a chunk that
// is really missing shows the route's error page instead of reloading forever).
window.addEventListener("vite:preloadError", (event) => {
    const last = Number(sessionStorage.getItem(reloadedKey) ?? 0);
    if (Date.now() - last < 60_000) {
        return;
    }

    event.preventDefault();
    sessionStorage.setItem(reloadedKey, String(Date.now()));
    window.location.reload();
});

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
