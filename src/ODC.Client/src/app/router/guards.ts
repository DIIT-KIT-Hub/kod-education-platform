import { data, redirect, type LoaderFunctionArgs } from "react-router";
import { organizationBase } from "@/shared/api/organization";
import { authContextQuery, hasPermission } from "@/shared/session/session";
import { queryClient } from "@/app/providers/queryClient";

/**
 * The page to come back to after signing in: the route without the organization's prefix (`/o/{code}`), which the
 * router puts back when it navigates there (else the address would double: `/o/fund/o/fund/…`).
 * @param url The requested address.
 * @param base The organization's prefix of the page (empty for the default organization).
 * @returns The path with the query string.
 */
export function returnPathOf(url: string, base: string): string {
    const address = new URL(url);
    const path =
        base && (address.pathname === base || address.pathname.startsWith(`${base}/`))
            ? address.pathname.slice(base.length) || "/"
            : address.pathname;
    return path + address.search;
}

/**
 * The sign-in page to show when a sign-in ended while the application was open, with the page to come back to. The
 * router's own location keeps the organization's prefix (`/o/{code}`), which the router adds again when it navigates,
 * so it is left out here (review M24).
 * @param location The router's location.
 * @param location.pathname The path, with the organization's prefix.
 * @param location.search The query string.
 * @param base The organization's prefix of the page (empty for the default organization).
 * @returns The address of the sign-in page.
 */
export function signInAfterExpiry(location: { pathname: string; search: string }, base: string): string {
    const back = returnPathOf(new URL(location.pathname + location.search, "https://localhost").href, base);
    return `/account/login?returnUrl=${encodeURIComponent(back)}`;
}

/**
 * The address of the requested page, for `returnUrl`.
 * @param request The navigation request.
 * @returns The path with the query string.
 */
function requestedPath(request: Request): string {
    return returnPathOf(request.url, organizationBase);
}

/**
 * An address with the page to come back to.
 * @param path The page to go to.
 * @param request The navigation request.
 * @returns The address.
 */
function withReturn(path: string, request: Request): string {
    const back = requestedPath(request);
    return back === "/" ? path : `${path}?returnUrl=${encodeURIComponent(back)}`;
}

/**
 * The pages of the cabinet: a signed-in user with a profile photo.
 * @param args The loader arguments.
 * @returns Nothing; redirects otherwise.
 */
export async function requireReadyUser({ request }: LoaderFunctionArgs): Promise<null> {
    const { user } = await queryClient.ensureQueryData(authContextQuery);
    if (!user) {
        throw redirect(withReturn("/account/login", request));
    }

    if (!user.photoId) {
        throw redirect(withReturn("/account/photo", request));
    }

    return null;
}

/**
 * Account pages of a signed-in user (password, photo).
 * @param args The loader arguments.
 * @returns Nothing; redirects to the sign-in otherwise.
 */
export async function requireUser({ request }: LoaderFunctionArgs): Promise<null> {
    const { user } = await queryClient.ensureQueryData(authContextQuery);
    if (!user) {
        throw redirect(withReturn("/account/login", request));
    }

    return null;
}

/**
 * The account activation: anonymous visitors (and the sign-in it starts); a signed-in user continues in the cabinet,
 * or on the photo page while the photo is missing.
 * @returns Nothing; redirects a signed-in user.
 */
export async function requireActivation(): Promise<null> {
    const { user } = await queryClient.ensureQueryData(authContextQuery);
    if (user) {
        throw redirect(user.photoId ? "/" : "/account/photo");
    }

    return null;
}

/**
 * The sign-in steps: a signed-in user goes to the cabinet.
 * @returns Nothing; redirects a signed-in user.
 */
export async function requireAnonymous(): Promise<null> {
    const { user } = await queryClient.ensureQueryData(authContextQuery);
    if (user) {
        throw redirect("/");
    }

    return null;
}

/**
 * A page of the people of the organization: a guest, and somebody without any organization, sees "access restricted" (403).
 * @returns Nothing.
 */
export async function requireMember(): Promise<null> {
    const { user, organization } = await queryClient.ensureQueryData(authContextQuery);
    if (!user || !organization || organization.access === "Guest") {
        throw data(null, { status: 403 });
    }

    return null;
}

/**
 * A page that needs one of the permissions: without them the route shows "access restricted" (403).
 * @param permissions The permission codes (any of them is enough).
 * @returns The loader.
 */
export function requirePermission(...permissions: string[]) {
    return async (): Promise<null> => {
        const { user } = await queryClient.ensureQueryData(authContextQuery);
        if (!user || !permissions.some((permission) => hasPermission(user, permission))) {
            throw data(null, { status: 403 });
        }

        return null;
    };
}
