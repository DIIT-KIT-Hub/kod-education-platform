import type { QueryClient } from "@tanstack/react-query";
import type { NavigateFunction } from "react-router";
import { restoreTheme } from "@/shared/lib/theme";
import { forgetPush } from "@/shared/push/pushDevice";
import { disconnectLive } from "@/shared/realtime/live";
import { forgetSignedOut, identityOf, reloadAuthContext } from "@/shared/session/session";
import { forgetLocally } from "@/shared/session/signedOut";
import { authApi } from "@/features/auth/api/authApi";

/**
 * The page of a sign-out the server has not confirmed yet. It is part of the application's first chunk: without a
 * connection no other could be loaded.
 */
export const unfinishedSignOutPath = "/account/sign-out";

/**
 * What the history entry of {@link unfinishedSignOutPath} carries.
 */
export interface UnfinishedSignOut {
    /** Marks the entry. */
    readonly signOut: "unfinished";
    /** The account whose sign-in is to end. */
    readonly userId: string;
}

/**
 * The mark of an unfinished sign-out: only one the person asked for here opens the page and is repeated there, a link to
 * its address signs nobody out.
 * @param userId The account whose sign-in is to end.
 * @returns The history state.
 */
export function unfinishedSignOut(userId: string): UnfinishedSignOut {
    return { signOut: "unfinished", userId };
}

/**
 * Reads the mark of an unfinished sign-out.
 * @param state The history state.
 * @returns The account whose sign-in is to end; null when the entry carries no mark.
 */
export function unfinishedAccount(state: unknown): string | null {
    if (typeof state !== "object" || state === null || !("signOut" in state) || state.signOut !== "unfinished") {
        return null;
    }

    return "userId" in state && typeof state.userId === "string" ? state.userId : null;
}

/**
 * Signs out and leads to the sign-in page. What this tab holds of the person goes even when the server cannot be reached
 * (a shared computer, audit WEB-08); the page of an unfinished sign-out then says that the sign-in still stands on the
 * server and repeats the request.
 * @param queryClient The query client.
 * @param navigate Goes to a page.
 */
export async function signOut(queryClient: QueryClient, navigate: NavigateFunction): Promise<void> {
    const userId = identityOf(queryClient) ?? "";
    let finished = false;
    // Before the request: the server closes the connection with the sign-in, and nobody is to ask it why.
    disconnectLive().catch(() => undefined);
    // While the sign-in still stands: whoever uses this browser next sees none of the person's notifications.
    await forgetPush();
    try {
        await authApi.logout();
        // The answer empties the browser's storage.
        restoreTheme();
        forgetSignedOut(queryClient);
        await reloadAuthContext(queryClient);
        finished = true;
    } catch {
        forgetLocally(queryClient);
    }

    await (finished
        ? navigate("/account/login", { replace: true })
        : navigate(unfinishedSignOutPath, { replace: true, state: unfinishedSignOut(userId) }));
}

/**
 * Repeats a sign-out the server did not confirm: the context tells whether the sign-in still stands and brings a current
 * antiforgery token. Somebody else who signed in in this browser meanwhile stays signed in.
 *
 * Only the account is compared, and that is a decision (review R6-C05): the context names no sign-in, so the person who
 * signed in again in another tab while this sign-out was unfinished cannot be told from the one who never got out, and
 * the repeat ends that new sign-in too. The mistake is on the safe side — the person asked this browser to sign them out
 * and at worst signs in once more —, while leaving a sign-in they asked to end would be the dangerous one.
 * @param queryClient The query client.
 * @param userId The account whose sign-in is to end.
 * @returns Whether that sign-in has ended.
 */
export async function finishSignOut(queryClient: QueryClient, userId: string): Promise<boolean> {
    try {
        const { user } = await reloadAuthContext(queryClient);
        if (user?.id === userId) {
            await authApi.logout();
            restoreTheme();
            await reloadAuthContext(queryClient);
        }

        return true;
    } catch {
        forgetLocally(queryClient);
        return false;
    }
}
