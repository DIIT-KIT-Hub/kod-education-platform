import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { RotateCw, Settings2 } from "lucide-react";
import { useId, useLayoutEffect, useRef, useState } from "react";
import { formatClock, formatNearMoment } from "@/shared/i18n/format";
import { LanguageSwitch } from "@/shared/session/LanguageSwitch";
import { BrandMark } from "@/shared/ui/Brand";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { modalsChanged } from "@/shared/ui/Toast";
import styles from "./MaintenanceOverlay.module.css";
import { checkNow } from "./status";
import { useMaintenanceClock } from "./useMaintenance";

/**
 * Covers the application while the cabinet is closed. It is a modal dialog of the whole window, so it stands above the dialogs
 * of the page too, which stay open under it with what was typed. It cannot be closed: it goes away when the maintenance ends,
 * and the focus returns to where it was.
 * @returns The page of the maintenance.
 */
export function MaintenanceOverlay() {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const { window, overrun, state, now } = useMaintenanceClock();
    const dialog = useRef<HTMLDialogElement>(null);
    const heading = useRef<HTMLHeadingElement>(null);
    const isLeaving = useRef(false);
    const headingId = useId();
    const [checking, setChecking] = useState(false);
    const until = window && !overrun ? formatNearMoment(window.endsAt, now) : null;
    const checkedAt = formatClock(state.now);
    const tabTitle = `${t`Кабінет на обслуговуванні`} · ${t`КОД`}`;

    useLayoutEffect(() => {
        const element = dialog.current;
        if (!element) {
            return;
        }

        const before = document.activeElement;
        isLeaving.current = false;
        element.showModal();
        heading.current?.focus();
        modalsChanged();
        return () => {
            isLeaving.current = true;
            element.close();
            modalsChanged();
            // Once the page is no longer inert: the browser's own return of the focus came too early for it.
            queueMicrotask(() => {
                if (!element.isConnected && before instanceof HTMLElement && before.isConnected) {
                    before.focus({ preventScroll: true });
                }
            });
        };
    }, []);

    // The title of the page under it stays the page's own: only the tab shows another one meanwhile.
    useLayoutEffect(() => {
        const before = document.title;
        document.title = tabTitle;
        return () => {
            if (document.title === tabTitle) {
                document.title = before;
            }
        };
    }, [tabTitle]);

    /**
     * Asks at once whether the maintenance is over.
     */
    async function check(): Promise<void> {
        setChecking(true);
        await checkNow(queryClient);
        setChecking(false);
    }

    return (
        <dialog
            ref={dialog}
            className={styles.overlay}
            data-maintenance-cover
            aria-labelledby={headingId}
            onCancel={(event) => event.preventDefault()}
            onClose={(event) => {
                // A browser lets a page refuse Escape only once and then closes the dialog by itself.
                if (event.target === event.currentTarget && !isLeaving.current && !event.currentTarget.open) {
                    event.currentTarget.showModal();
                }
            }}
        >
            <div className={styles.page}>
                <header className={styles.brand}>
                    <BrandMark compact /> {t`КОД`}
                    <LanguageSwitch />
                </header>
                <div className={styles.content}>
                    <h1 id={headingId} ref={heading} tabIndex={-1}>
                        {t`Кабінет на обслуговуванні`}
                    </h1>
                    {window?.message && <p>{window.message}</p>}
                    {until && <p className={styles.until}>{t`Орієнтовно до ${until} за київським часом`}</p>}
                    {overrun && <p className={styles.until}>{t`Обслуговування триває довше, ніж планували. Вибачте за незручності.`}</p>}
                    <p>
                        {t`Сторінка оновиться сама, щойно ми закінчимо. Збережені дані на місці, а те, що Ви не встигли зберегти, залишилося у формі.`}
                    </p>
                    <div className={styles.actions}>
                        <Button icon={RotateCw} busy={checking} onClick={() => void check()}>
                            {t`Перевірити зараз`}
                        </Button>
                        {state.canManage && (
                            <ButtonLink to="/admin/maintenance" variant="secondary" icon={Settings2}>
                                {t`Керувати обслуговуванням`}
                            </ButtonLink>
                        )}
                    </div>
                    <p className={styles.checked}>{t`Остання перевірка: ${checkedAt}`}</p>
                </div>
            </div>
        </dialog>
    );
}
