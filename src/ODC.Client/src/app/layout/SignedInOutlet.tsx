import { Outlet } from "react-router";
import { SignedInUserContext, useAuthContext } from "@/shared/session/session";

/**
 * The parent of the routes behind the sign-in guards. When a sign-in ends (signing out, a 401 that ended it, the photo
 * step's "sign in as someone else"), the auth context is read again before the router leaves for the sign-in page; in
 * between, the pages still mounted would render without a user (`useCurrentUser` throws). This outlet renders nothing
 * then, so they unmount instead; a page that renders on its own before that (one of its queries settled) reads the user
 * this outlet last provided.
 * @returns The child route, or nothing without a user.
 */
export function SignedInOutlet() {
    const { user } = useAuthContext();
    if (!user) {
        return null;
    }

    return (
        <SignedInUserContext value={user}>
            <Outlet />
        </SignedInUserContext>
    );
}
