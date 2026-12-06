import { I18nProvider } from "@lingui/react";
import { QueryClientProvider } from "@tanstack/react-query";
import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { RouterProvider } from "react-router";
import { z } from "zod";
import { router } from "@/app/router/router";
import { queryClient } from "@/app/providers/queryClient";
import { onUnauthorized } from "@/shared/api/client";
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
// location is the route without the organization's prefix, which the router adds again.
onUnauthorized(() => {
    if (signingOut) {
        return;
    }

    signingOut = true;
    void disconnectLive();
    const { pathname, search } = router.state.location;
    forgetSignedOut(queryClient);
    void reloadAuthContext(queryClient)
        .then(() => router.navigate(`/account/login?returnUrl=${encodeURIComponent(pathname + search)}`, { replace: true }))
        .finally(() => {
            signingOut = false;
        });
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
