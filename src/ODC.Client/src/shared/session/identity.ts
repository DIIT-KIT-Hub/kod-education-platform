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
 * How long after a question caused by another tab's message the next one may come: whatever the tabs tell each other, a
 * page does not flood the server.
 */
export const messageCheckInterval = 2000;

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
 * Who hears that nothing holds the page any more.
 */
const releaseListeners = new Set<() => void>();

/**
 * Keeps the page while the component is shown, whoever signs in or out in another tab: for a page that holds no data of
 * the cabinet but something a reload would lose for good (recovery codes shown once, a sign-out still to be repeated, the
 * file a visitor is signing). What the page missed meanwhile is asked for once it is let go.
 * @param holds Whether the page is held; by default always.
 */
export function usePageHold(holds = true): void {
    useEffect(() => {
        if (!holds) {
            return;
        }

        held++;
        return () => {
            held--;
            if (held === 0) {
                releaseListeners.forEach((listener) => listener());
            }
        };
    }, [holds]);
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
 * forgot. A message is only a reason to ask the server (review R6-C04): it may be late or wrong — a tab whose sign-out got
 * no answer has forgotten the person, whose sign-in still stands —, and a page left for nothing loses the work not saved
 * yet. A page that shows somebody else than the server names forgets everything and leaves. A message may also be missed
 * (a browser without the channel, a frozen tab), so the server is asked as well when the page is shown again and when it
 * refused the antiforgery token, which is bound to the identity.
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
    let stopped = false;
    /** Whether a message came while the server was answering: that answer may be older than what the message tells. */
    let heard = false;
    let messageTimer: ReturnType<typeof setTimeout> | undefined;
    /** The earliest moment of the next question caused by a message. */
    let nextForMessage = 0;
    /** Whether something told of another identity while the page was held (review R6-E01). */
    let missed = false;

    /**
     * Forgets the person of this page and leaves it to the identity the browser has now.
     * @param userId The identity.
     */
    function follow(userId: string | null): void {
        if (leaving || stopped) {
            return;
        }

        if (held > 0) {
            missed = true;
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
     * @returns False when the server did not answer.
     */
    async function check(): Promise<boolean> {
        const before = identityOf(queryClient);
        if (before === undefined || leaving || checking) {
            return true;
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

            return true;
        } catch {
            // Asked again when the page is shown the next time.
            return false;
        } finally {
            checking = false;
            if (heard) {
                heard = false;
                planCheck();
            }
        }
    }

    /**
     * Plans the question a message of another tab asks for: at once, or when the pause after the last such question is
     * over. All the messages until then share it.
     */
    function planCheck(): void {
        if (messageTimer !== undefined || leaving || stopped) {
            return;
        }

        messageTimer = setTimeout(() => void checkForMessage(), Math.max(0, nextForMessage - Date.now()));
    }

    /**
     * Asks the server because of a message. Without an answer the message still stands, so the question is repeated.
     */
    async function checkForMessage(): Promise<void> {
        messageTimer = undefined;
        if (held > 0) {
            missed = true;
            return;
        }

        if (checking) {
            heard = true;
            return;
        }

        nextForMessage = Date.now() + messageCheckInterval;
        if (!(await check())) {
            nextForMessage = Date.now() + identityCheckInterval;
            planCheck();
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
     * Hears whose sign-in another tab found, and asks the server when it is another one than this page shows.
     * @param event The message.
     */
    function onMessage(event: MessageEvent<unknown>): void {
        const own = identityOf(queryClient);
        if (own === undefined || !isIdentity(event.data) || event.data.userId === own) {
            return;
        }

        if (held > 0) {
            missed = true;
        } else if (checking) {
            heard = true;
        } else {
            planCheck();
        }
    }

    /**
     * Asks for what a held page missed, now that it may be left: the next page must not show the former person's data.
     */
    function onRelease(): void {
        if (missed) {
            missed = false;
            planCheck();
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
    releaseListeners.add(onRelease);

    return () => {
        stopped = true;
        clearTimeout(messageTimer);
        releaseListeners.delete(onRelease);
        stopReading();
        api.eject(refusals);
        document.removeEventListener("visibilitychange", onVisible);
        channel?.close();
    };
}
