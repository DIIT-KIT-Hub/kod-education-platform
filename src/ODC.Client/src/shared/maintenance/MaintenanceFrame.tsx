import type { ReactNode } from "react";
import { useLocation } from "react-router";
import { useAuthContext } from "@/shared/session/session";
import { MaintenanceAnnouncer } from "./MaintenanceAnnouncer";
import { MaintenanceBypassStrip } from "./MaintenanceBypassStrip";
import { MaintenanceOverlay } from "./MaintenanceOverlay";
import { MaintenanceSync } from "./MaintenanceSync";
import { useMaintenance } from "./useMaintenance";

/** The pages anybody may open, the sign-in among them: they stay within reach and show the banner instead. */
const publicPages = /^\/(account|unsubscribe|sign|sign-file|about-emails|verify)(\/|$)/;

/** The page that ends the maintenance. */
const managingPage = /^\/admin\/maintenance(\/|$)/;

/**
 * Stands around every page (once, in the root layout): keeps the state of the maintenance current, tells of it, and covers the
 * application while the cabinet is closed. The page under the cover stays as it is, only out of reach, so nothing typed is
 * lost.
 * @param props The props.
 * @param props.children The pages.
 * @returns The pages with what the maintenance adds.
 */
export function MaintenanceFrame({ children }: { readonly children: ReactNode }) {
    const { phase, bypass, canManage } = useMaintenance();
    const { pathname } = useLocation();
    const isSignedIn = useAuthContext().user !== null;
    const isWithinReach = !isSignedIn || publicPages.test(pathname) || (canManage && managingPage.test(pathname));
    const covered = phase === "Full" && !bypass && !isWithinReach;
    return (
        <>
            <MaintenanceBypassStrip />
            <div inert={covered}>{children}</div>
            {covered && <MaintenanceOverlay />}
            <MaintenanceAnnouncer />
            <MaintenanceSync />
        </>
    );
}
