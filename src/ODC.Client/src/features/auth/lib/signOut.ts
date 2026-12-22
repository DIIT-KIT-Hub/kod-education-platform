import type { QueryClient } from "@tanstack/react-query";
import type { NavigateFunction } from "react-router";
import { disconnectLive } from "@/shared/realtime/live";
import { authContextQuery, forgetSignedOut, reloadAuthContext } from "@/shared/session/session";
import { authApi } from "@/features/auth/api/authApi";

/**
 * The page of a sign-out the server has not confirmed yet. It is part of the application's first chunk: without a
 * connection no other could be loaded.
 */
export const unfinishedSignOutPath = "/account/sign-out";

/**
 * What the history entry of {@link unfinishedSignOutPath} carries: only a sign-out the person asked for here opens the
 * page and is repeated there, a link to its address signs nobody out.
 */
export const unfinishedSignOut = { signOut: "unfinished" } as const;

/**
 * Removes the person from the application without asking the server: the live connection ends, everything loaded for
 * them and their own identity leave the cache.
 * @param queryClient The query client.
 */
async function forgetLocally(queryClient: QueryClient): Promise<void> {
    await disconnectLive().catch(() => undefined);
    forgetSignedOut(queryClient);
    queryClient.setQueryData(authContextQuery.queryKey, (context) =>
        context ? { ...context, user: null, organization: null, organizations: [] } : context,
    );
}

/**
 * Signs out and leads to the sign-in page. What this tab holds of the person goes even when the server cannot be reached
 * (a shared computer, audit WEB-08); the page of an unfinished sign-out then says that the sign-in still stands on the
 * server and repeats the request.
 * @param queryClient The query client.
 * @param navigate Goes to a page.
 */
export async function signOut(queryClient: QueryClient, navigate: NavigateFunction): Promise<void> {
    let finished = false;
    try {
        await authApi.logout();
        await disconnectLive().catch(() => undefined);
        forgetSignedOut(queryClient);
        await reloadAuthContext(queryClient);
        finished = true;
    } catch {
        await forgetLocally(queryClient);
    }

    await (finished
        ? navigate("/account/login", { replace: true })
        : navigate(unfinishedSignOutPath, { replace: true, state: unfinishedSignOut }));
}

/**
 * Repeats a sign-out the server did not confirm: the context tells whether the sign-in still stands and brings a current
 * antiforgery token.
 * @param queryClient The query client.
 * @returns Whether the sign-in has ended.
 */
export async function finishSignOut(queryClient: QueryClient): Promise<boolean> {
    try {
        if ((await reloadAuthContext(queryClient)).user) {
            await authApi.logout();
            await reloadAuthContext(queryClient);
        }

        return true;
    } catch {
        await forgetLocally(queryClient);
        return false;
    }
}
