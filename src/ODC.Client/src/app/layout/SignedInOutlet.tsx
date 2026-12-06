import { Outlet } from "react-router";
import { useAuthContext } from "@/shared/session/session";

/**
 * The parent of the routes behind the sign-in guards. When a sign-in ends (signing out, a 401 that ended it, the photo
 * step's "sign in as someone else"), the auth context is read again before the router leaves for the sign-in page; in
 * between, the pages still mounted would render without a user (`useCurrentUser` throws). This outlet renders nothing
 * then, so they unmount instead.
 * @returns The child route, or nothing without a user.
 */
export function SignedInOutlet() {
    const { user } = useAuthContext();
    return user ? <Outlet /> : null;
}
