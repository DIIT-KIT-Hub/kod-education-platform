import { hashKey, type QueryClient } from "@tanstack/react-query";
import type { Middleware } from "openapi-fetch";
import { useEffect } from "react";
import { api, setAntiforgeryToken } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import { authContextQuery, identityOf } from "./session";
import { sessionChannel } from "./sessionWatch";
import { forgetLocally } from "./signedOut";

/**
 * How often a page shown again asks at most who is signed in.
 */
export const identityCheckInterval = 15_000;

/**
 * How long the pages have to leave the screen before the application is loaded anew.
 */
const unmountPause = 50;

/**
 * What the tabs tell each other: whose sign-in this browser has. Nothing else of the person goes through the channel.
 */
interface IdentityMessage {
    /** The account's identifier; null when nobody is signed in. */
    readonly userId: string | null;
}

/**
 * The hash of the start context's query.
 */
const contextHash = hashKey(authContextQuery.queryKey);

/**
 * How many components in sight must not be lost to a reload.
 */
let held = 0;

/**
 * Keeps the page while the component is shown, whoever signs in or out in another tab: for a page that holds no data of
 * the cabinet but something a reload would lose for good (recovery codes shown once, a sign-out still to be repeated).
 */
export function usePageHold(): void {
    useEffect(() => {
        held++;
        return () => {
            held--;
        };
    }, []);
}

/**
 * Tells whether a message of another tab names an identity (the same channel carries the end of the sign-in).
 * @param value The message.
 * @returns True when it does.
 */
function isIdentity(value: unknown): value is IdentityMessage {
    return typeof value === "object" && value !== null && "userId" in value && (value.userId === null || typeof value.userId === "string");
}

/**
 * Tells whether an answer refuses the antiforgery token, which is bound to the identity.
 * @param answer A copy of the answer (its body is read).
 * @returns True when it does.
 */
async function refusesToken(answer: Response): Promise<boolean> {
    try {
        const problem: unknown = await answer.json();
        return typeof problem === "object" && problem !== null && "code" in problem && problem.code === "antiforgery";
    } catch {
        // Not a problem of the server (a proxy's page): an ordinary refusal.
        return false;
    }
}

/**
 * Keeps the page to the person who is signed in in this browser. The tabs share the cookies, so a sign-out or another
 * person's sign-in in one of them changes the identity of all: every tab tells the others whose context it loaded or
 * forgot, and one that shows somebody else forgets everything and leaves. A message may be missed (a browser without the
 * channel, a frozen tab), so the server is also asked when the page is shown again and when it refused the antiforgery
 * token, which is bound to the identity.
 * @param queryClient The query client.
 * @param leave Loads the application anew: at the sign-in page for null, else where it stands.
 * @returns Ends the watch.
 */
export function watchIdentity(queryClient: QueryClient, leave: (userId: string | null) => void): () => void {
    const channel = typeof BroadcastChannel === "undefined" ? null : new BroadcastChannel(sessionChannel);
    let known = identityOf(queryClient);
    let leaving = false;
    let checking = false;
    let checkedAt = 0;

    /**
     * Forgets the person of this page and leaves it to the identity the browser has now.
     * @param userId The identity.
     */
    function follow(userId: string | null): void {
        if (leaving || held > 0) {
            return;
        }

        // First: what this page forgets on its way out is no news for the other tabs.
        leaving = true;
        forgetLocally(queryClient);
        // The pages unmount before the reload, so an editor with unsaved work does not stop it with a question.
        setTimeout(() => leave(userId), unmountPause);
    }

    /**
     * Asks the server who is signed in. The answer does not go into the cache: nothing of the new identity may show beside
     * the data of the former one.
     */
    async function check(): Promise<void> {
        const before = identityOf(queryClient);
        if (before === undefined || leaving || checking) {
            return;
        }

        checking = true;
        checkedAt = Date.now();
        try {
            const context = await unwrap(api.GET("/api/v1/auth/context"));
            // A sign-in or a sign-out of this page meanwhile has loaded a newer context.
            if (identityOf(queryClient) === before) {
                setAntiforgeryToken(context.antiforgeryToken);
                const current = context.user?.id ?? null;
                if (current !== before) {
                    follow(current);
                }
            }
        } catch {
            // Asked again when the page is shown the next time.
        } finally {
            checking = false;
        }
    }

    /**
     * Asks on a page shown again.
     */
    function onVisible(): void {
        if (document.visibilityState === "visible" && held === 0 && Date.now() - checkedAt >= identityCheckInterval) {
            void check();
        }
    }

    /**
     * Hears whose sign-in another tab found.
     * @param event The message.
     */
    function onMessage(event: MessageEvent<unknown>): void {
        const own = identityOf(queryClient);
        if (own !== undefined && isIdentity(event.data) && event.data.userId !== own) {
            follow(event.data.userId);
        }
    }

    const stopReading = queryClient.getQueryCache().subscribe((event) => {
        if (leaving || event.type !== "updated" || event.action.type !== "success" || event.query.queryHash !== contextHash) {
            return;
        }

        const before = known;
        known = identityOf(queryClient);
        if (before && known && before !== known) {
            // A context read again for another reason (the language) brought somebody else.
            follow(known);
        } else if (known !== undefined) {
            channel?.postMessage({ userId: known } satisfies IdentityMessage);
        }
    });
    /**
     * Asks after a request whose antiforgery token was refused.
     * @param answer A copy of the answer.
     */
    async function onRefused(answer: Response): Promise<void> {
        if (await refusesToken(answer)) {
            await check();
        }
    }

    const refusals: Middleware = {
        onResponse({ response }) {
            if (response.status === 400) {
                void onRefused(response.clone());
            }
        },
    };
    api.use(refusals);
    document.addEventListener("visibilitychange", onVisible);
    channel?.addEventListener("message", onMessage);

    return () => {
        stopReading();
        api.eject(refusals);
        document.removeEventListener("visibilitychange", onVisible);
        channel?.close();
    };
}
