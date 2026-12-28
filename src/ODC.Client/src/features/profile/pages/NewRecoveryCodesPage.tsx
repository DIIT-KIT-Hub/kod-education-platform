import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { ArrowRight } from "lucide-react";
import { useEffect, useState } from "react";
import { Navigate, useNavigate } from "react-router";
import { organizationBase } from "@/shared/api/organization";
import { describeError } from "@/shared/api/problem";
import { disconnectLive } from "@/shared/realtime/live";
import { usePageHold } from "@/shared/session/identity";
import { Button } from "@/shared/ui/Button";
import { CopyButton } from "@/shared/ui/CopyButton";
import { DocumentTitle } from "@/shared/ui/DocumentTitle";
import { toast } from "@/shared/ui/Toast";
import { forgetNewRecoveryCodes, newRecoveryCodes, sameSignIn, securityPath } from "@/features/profile/lib/newRecoveryCodes";
import styles from "./NewRecoveryCodesPage.module.css";

/**
 * The recovery codes made in the profile (new codes, or a new authenticator), shown once on a page of their own (review
 * R6-C05). On the security page a sign-out or another person's sign-in in another tab loaded the application anew, and the
 * codes, which the server answers only once, were gone while the former ones no longer worked. This page stands outside
 * the shell and shows nothing of the cabinet, so it may hold the tab until the person goes on. Without codes — the page
 * loaded again, opened by its address or reached by "back" or "forward" — it leads to the security settings.
 * @returns The page.
 */
export function NewRecoveryCodesPage() {
    // Read once: the codes stay in sight whatever becomes of the place they were kept in.
    const [codes] = useState(newRecoveryCodes);

    return codes === null ? <Navigate to={securityPath} replace /> : <ShownCodes codes={codes} />;
}

/**
 * Props of {@link ShownCodes}.
 */
interface ShownCodesProps {
    /** The codes. */
    readonly codes: readonly string[];
}

/**
 * The codes with the way to copy them and the way back to the profile.
 * @param props The props.
 * @returns The content of the page.
 */
function ShownCodes({ codes }: ShownCodesProps) {
    const { t } = useLingui();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const [busy, setBusy] = useState(false);
    // Whoever signs in or out in another tab: the codes are shown only once.
    usePageHold();

    useEffect(() => {
        // Nothing here listens to the live connection the shell left behind. When it fails, it asks the server whether
        // the sign-in stands, and the answer that it ended would lead from this page to the sign-in.
        disconnectLive().catch(() => undefined);
        return forgetNewRecoveryCodes;
    }, []);

    /**
     * Goes back to the security settings: inside the application for the person the codes belong to; loaded anew when
     * somebody else is signed in by now, or nobody (the sign-in page then leads there).
     */
    async function proceed(): Promise<void> {
        setBusy(true);
        try {
            if (await sameSignIn(queryClient)) {
                await navigate(securityPath, { replace: true });
            } else {
                window.location.replace(`${organizationBase}${securityPath}`);
            }
        } catch (failure) {
            // The codes stay in sight for another try.
            toast(describeError(failure, t`Не вдалося зв'язатися з сервером. Спробуйте ще раз.`), { tone: "error" });
        }

        setBusy(false);
    }

    return (
        <main className={styles.page}>
            <DocumentTitle>{t`Нові резервні коди`}</DocumentTitle>
            <h1 className={styles.title}>{t`Нові резервні коди`}</h1>
            <p className={styles.text}>{t`Збережіть нові коди зараз: вдруге їх не буде показано.`}</p>
            <div className={styles.secret}>
                <ul className={styles.codes}>
                    {codes.map((code) => (
                        <li key={code}>{code}</li>
                    ))}
                </ul>
            </div>
            <p className={styles.text}>
                {t`Попередні коди вже не діють. Нові залишаться на цій сторінці, доки Ви не повернетеся до профілю.`}
            </p>
            <div className={styles.actions}>
                <CopyButton value={codes.join("\n")}>{t`Скопіювати коди`}</CopyButton>
                <Button iconEnd={ArrowRight} busy={busy} onClick={() => void proceed()}>
                    {t`Повернутися до профілю`}
                </Button>
            </div>
        </main>
    );
}
