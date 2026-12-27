import { Outlet, ScrollRestoration } from "react-router";
import { MaintenanceFrame } from "@/shared/maintenance";
import { StepUpHost } from "@/shared/session/StepUpHost";
import global from "@/shared/styles/global.module.css";
import { ConfirmHost } from "@/shared/ui/ConfirmHost";
import { ToastRegion } from "@/shared/ui/Toast";

/**
 * The root of every page: the global styles, what a maintenance of the cabinet adds, notifications, the
 * confirmation dialogs and scroll restoration.
 * @returns The layout.
 */
export function RootLayout() {
    return (
        <div className={global.root}>
            <MaintenanceFrame>
                <Outlet />
            </MaintenanceFrame>
            <ToastRegion />
            <ConfirmHost />
            <StepUpHost />
            <ScrollRestoration />
        </div>
    );
}
