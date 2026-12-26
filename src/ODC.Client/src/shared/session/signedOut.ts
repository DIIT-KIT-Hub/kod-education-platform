import type { QueryClient } from "@tanstack/react-query";
import { disconnectLive } from "@/shared/realtime/live";
import { showColors } from "@/shared/lib/interfaceColors";
import { restoreTheme } from "@/shared/lib/theme";
import { authContextQuery, forgetSignedOut, identityOf, reloadAuthContext } from "./session";

/**
 * How long the sign-in page waits at most for the new start context: a server that is restarting must not hold it back.
 */
export const longestContextWait = 3000;

/**
 * Removes the person from the application at once, without asking the server: the live connection ends, everything loaded
 * for them, their colours and their own identity leave the page (`SignedInOutlet` then renders nothing). The theme is the
 * browser's own and stays.
 * @param queryClient The query client.
 */
export function forgetLocally(queryClient: QueryClient): void {
    disconnectLive().catch(() => undefined);
    forgetSignedOut(queryClient);
    queryClient.setQueryData(authContextQuery.queryKey, (context) =>
        context ? { ...context, user: null, organization: null, organizations: [], duties: [] } : context,
    );
    showColors({ light: null, dark: null });
    restoreTheme();
}

/**
 * What the application gives the handler of an ended sign-in.
 */
export interface EndedSignInOptions {
    /** The query client. */
    readonly queryClient: QueryClient;
    /** The address of the sign-in page that leads back to the page in sight. */
    readonly signInAddress: () => string;
    /** Goes to an address inside the application. */
    readonly goTo: (address: string) => Promise<void>;
}

/**
 * Makes the handler of a 401 that ended the sign-in while the application was open (signed out elsewhere, blocked,
 * expired): the person leaves the page at once, then the start context is loaded for the visitor and the sign-in page
 * opens, whether or not the server answered. The parallel requests of a page all answer 401: one of them is enough, and a
 * late one about a person already forgotten changes nothing. The server may empty the browser's storage with each of
 * these answers, so the theme is written back every time.
 * @param options What the application gives.
 * @returns The handler.
 */
export function endedSignInHandler({ queryClient, signInAddress, goTo }: EndedSignInOptions): () => void {
    let running = false;

    /**
     * Opens the sign-in page once the context is there, or without it.
     * @param address The address of the sign-in page.
     */
    async function leave(address: string): Promise<void> {
        await Promise.race([
            reloadAuthContext(queryClient).catch(() => undefined),
            new Promise<void>((resolve) => {
                setTimeout(resolve, longestContextWait);
            }),
        ]);
        restoreTheme();
        await goTo(address);
    }

    return () => {
        restoreTheme();
        if (running || identityOf(queryClient) === null) {
            return;
        }

        running = true;
        const address = signInAddress();
        forgetLocally(queryClient);
        void leave(address).finally(() => {
            running = false;
        });
    };
}
