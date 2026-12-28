import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { LogOut, WifiOff } from "lucide-react";
import { useEffect, useEffectEvent, useRef, useState } from "react";
import { Navigate, useLocation, useNavigate } from "react-router";
import { finishSignOut, unfinishedAccount } from "@/features/auth/lib/signOut";
import { usePageHold } from "@/shared/session/identity";
import { Button } from "@/shared/ui/Button";
import { DocumentTitle } from "@/shared/ui/DocumentTitle";
import { EmptyState } from "@/shared/ui/EmptyState";

/**
 * How often an unfinished sign-out is repeated on its own.
 */
const retryInterval = 15_000;

/**
 * Shown when the server did not confirm a sign-out: this tab holds nothing of the person any more, but the sign-in still
 * stands on the server. The page repeats the sign-out when the connection comes back, every few seconds and on demand.
 * The other tabs of the cabinet ask the server, find that sign-in and keep their data on the screen, so the page tells
 * the person to close them (review R6-D06).
 * @returns The page.
 */
export function SignOutPage() {
    const { t } = useLingui();
    const location = useLocation();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const account = unfinishedAccount(location.state);
    const unfinished = account !== null;
    const running = useRef(false);
    const [busy, setBusy] = useState(false);
    // A tab loaded again meanwhile still finds the sign-in and says so: this one has to finish the sign-out.
    usePageHold();

    /**
     * Repeats the sign-out, one attempt at a time.
     * @param visible Whether the button shows it (an attempt the person asked for).
     */
    async function attempt(visible: boolean): Promise<void> {
        if (running.current || account === null) {
            return;
        }

        running.current = true;
        setBusy(visible);
        const finished = await finishSignOut(queryClient, account);
        running.current = false;
        setBusy(false);
        if (finished) {
            await navigate("/account/login", { replace: true });
        }
    }

    const repeat = useEffectEvent(() => void attempt(false));

    useEffect(() => {
        if (!unfinished) {
            return;
        }

        const again = () => repeat();
        const timer = setInterval(again, retryInterval);
        window.addEventListener("online", again);
        return () => {
            clearInterval(timer);
            window.removeEventListener("online", again);
        };
    }, [unfinished]);

    if (!unfinished) {
        return <Navigate to="/" replace />;
    }

    return (
        <>
            <DocumentTitle>{t`Вихід не завершено`}</DocumentTitle>
            <EmptyState
                page
                icon={WifiOff}
                title={t`Вихід не завершено`}
                text={t`Сервер не відповів, тому Ваш сеанс у цьому браузері ще діє. З цієї вкладки дані кабінету вже прибрано, але інші вкладки кабінету ще показують їх: закрийте їх. Цю вкладку не закривайте: кабінет повторить вихід, щойно з'явиться зв'язок. Якщо комп'ютер не Ваш, а чекати не можна, видаліть у налаштуваннях браузера дані цього сайту.`}
            >
                <Button icon={LogOut} busy={busy} onClick={() => void attempt(true)}>
                    {t`Повторити вихід`}
                </Button>
            </EmptyState>
        </>
    );
}
