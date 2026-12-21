import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { LogOut } from "lucide-react";
import { NavLink, useNavigate } from "react-router";
import { authApi } from "@/features/auth/api/authApi";
import { describeError } from "@/shared/api/problem";
import { disconnectLive } from "@/shared/realtime/live";
import { forgetSignedOut, reloadAuthContext, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Avatar } from "@/shared/ui/Avatar";
import { Button } from "@/shared/ui/Button";
import { confirm } from "@/shared/ui/ConfirmHost";
import { toast } from "@/shared/ui/Toast";
import styles from "./AppShell.module.css";

/**
 * Props of {@link UserMenu}.
 */
export interface UserMenuProps {
    /** Called when the profile is chosen (closes the drawer). */
    readonly onNavigate?: () => void;
}

/**
 * The signed-in user's card: profile link and sign-out.
 * @param props The props.
 * @returns The card.
 */
export function UserMenu({ onNavigate }: UserMenuProps) {
    const { t } = useLingui();
    const user = useCurrentUser();
    const navigate = useNavigate();
    const queryClient = useQueryClient();

    /**
     * Signs out after a confirmation.
     */
    async function signOut(): Promise<void> {
        if (!(await confirm({ title: t`Вийти з кабінету?`, confirmText: t`Вийти` }))) {
            return;
        }

        try {
            await authApi.logout();
            await disconnectLive();
            forgetSignedOut(queryClient);
            await reloadAuthContext(queryClient);
            await navigate("/account/login", { replace: true });
        } catch (error) {
            toast(describeError(error, t`Не вдалося вийти. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    return (
        <div className={styles.user}>
            <NavLink
                className={({ isActive }) => [styles.userCard, isActive && styles.current].filter(Boolean).join(" ")}
                to="/profile"
                title={user.fullName}
                onClick={onNavigate}
            >
                <Avatar name={user.fullName} photoId={user.photoId} decorative />
                <span className={styles.userText}>
                    <span className={[layout.strong, layout.truncate].join(" ")}>{user.shortName}</span>
                    <span className={[layout.textXs, layout.muted].join(" ")}>{t`Мій профіль`}</span>
                </span>
            </NavLink>
            <div className={[layout.row, styles.userActions].join(" ")}>
                <Button variant="ghost" size="sm" iconOnly icon={LogOut} onClick={() => void signOut()}>
                    {t`Вийти`}
                </Button>
            </div>
        </div>
    );
}
