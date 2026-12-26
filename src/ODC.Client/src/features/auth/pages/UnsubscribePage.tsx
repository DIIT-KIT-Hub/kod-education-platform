import { useLingui } from "@lingui/react/macro";
import { BellOff, Check } from "lucide-react";
import { useState } from "react";
import { useLocation } from "react-router";
import { describeError } from "@/shared/api/problem";
import type { UnsubscribedDto } from "@/shared/api/schema";
import { notificationCategoryNames } from "@/shared/i18n/display";
import { Alert } from "@/shared/ui/Alert";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { authApi } from "@/features/auth/api/authApi";
import { AuthHeader } from "@/features/auth/components/AuthHeader";

/**
 * The page of the unsubscribe link of an e-mail, open without a sign-in. Opening it changes nothing — mail programs open
 * links to check them —: only the button stops the e-mails. The token comes in the fragment, which no server sees.
 * @returns The page.
 */
export function UnsubscribePage() {
    const { t } = useLingui();
    const token = new URLSearchParams(useLocation().hash.slice(1)).get("token") ?? "";
    const [busy, setBusy] = useState(false);
    const [done, setDone] = useState<UnsubscribedDto | null>(null);
    const [error, setError] = useState<string | null>(null);

    /**
     * Stops the e-mails.
     */
    async function unsubscribe(): Promise<void> {
        setBusy(true);
        setError(null);
        try {
            setDone(await authApi.unsubscribe(token));
        } catch (failure) {
            setError(describeError(failure, t`Не вдалося вимкнути листи. Спробуйте ще раз.`));
        } finally {
            setBusy(false);
        }
    }

    if (done) {
        const category = done.category && t(notificationCategoryNames[done.category]);
        return (
            <>
                <AuthHeader
                    doneIcon={Check}
                    title={t`Листи вимкнено`}
                    text={
                        category
                            ? t`Листи про сповіщення «${category}» більше не надходитимуть. У кабінеті ці сповіщення залишаться.`
                            : t`Листи про сповіщення більше не надходитимуть. У кабінеті сповіщення залишаться.`
                    }
                />
                <ButtonLink to="/profile/notifications" variant="secondary">
                    {t`Налаштування сповіщень`}
                </ButtonLink>
            </>
        );
    }

    if (!token) {
        return (
            <>
                <AuthHeader
                    icon={BellOff}
                    title={t`Посилання неповне`}
                    text={t`Відкрийте посилання з листа ще раз або змініть налаштування сповіщень у профілі.`}
                />
                <ButtonLink to="/profile/notifications" variant="secondary">
                    {t`Налаштування сповіщень`}
                </ButtonLink>
            </>
        );
    }

    return (
        <>
            <AuthHeader
                icon={BellOff}
                title={t`Вимкнути листи про сповіщення?`}
                text={t`Кабінет більше не надсилатиме листів, від яких відписує це посилання. Листи про безпеку облікового запису надходитимуть і далі.`}
            />
            {error && <Alert tone="danger">{error}</Alert>}
            <Button icon={BellOff} busy={busy} onClick={() => void unsubscribe()}>
                {t`Вимкнути листи`}
            </Button>
        </>
    );
}
