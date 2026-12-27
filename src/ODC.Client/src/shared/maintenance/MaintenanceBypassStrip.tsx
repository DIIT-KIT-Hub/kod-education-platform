import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { ShieldAlert } from "lucide-react";
import { useLayoutEffect, useRef, useState } from "react";
import { Link } from "react-router";
import { api } from "@/shared/api/client";
import { describeError, unwrap } from "@/shared/api/problem";
import { Icon } from "@/shared/ui/Icon";
import { toast } from "@/shared/ui/Toast";
import styles from "./MaintenanceBypassStrip.module.css";
import { maintenanceKeys } from "./status";
import { useMaintenance } from "./useMaintenance";

/** The height of the strip: what sticks to the top of the window stands under it. */
const heightProperty = "--ds-strip-height";

/**
 * Reminds a platform administrator on every page that they work in spite of the maintenance, unlike everybody else.
 * @returns The strip, or null without the bypass.
 */
export function MaintenanceBypassStrip() {
    const { phase, bypass } = useMaintenance();
    return bypass && (phase === "ReadOnly" || phase === "Full") ? <Strip closed={phase === "Full"} /> : null;
}

/**
 * The strip itself.
 * @param props The props.
 * @param props.closed Whether the cabinet is closed for everybody else.
 * @returns The strip.
 */
function Strip({ closed }: { readonly closed: boolean }) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const strip = useRef<HTMLElement>(null);
    const [busy, setBusy] = useState(false);

    useLayoutEffect(() => {
        const element = strip.current;
        if (!element) {
            return;
        }

        const { style } = document.documentElement;
        const measure = () => style.setProperty(heightProperty, `${element.offsetHeight}px`);
        measure();
        const sizes = typeof ResizeObserver === "function" ? new ResizeObserver(measure) : null;
        sizes?.observe(element);
        return () => {
            sizes?.disconnect();
            style.removeProperty(heightProperty);
        };
    }, []);

    /**
     * Ends the bypass of this sign-in.
     */
    async function turnOff(): Promise<void> {
        setBusy(true);
        try {
            await unwrap(api.DELETE("/api/v1/maintenance/bypass"));
            await queryClient.invalidateQueries({ queryKey: maintenanceKeys.all });
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося вимкнути обхід. Спробуйте ще раз.`), { tone: "error" });
        }

        setBusy(false);
    }

    return (
        <section ref={strip} className={styles.strip} aria-label={t`Обхід обслуговування`}>
            <p className={styles.text}>
                <Icon icon={ShieldAlert} size="sm" />
                <span>
                    {closed
                        ? t`Ви працюєте в обхід обслуговування. Інші користувачі зараз не мають доступу.`
                        : t`Ви працюєте в обхід обслуговування. Інші користувачі зараз не можуть вносити зміни.`}
                </span>
            </p>
            <div className={styles.actions}>
                <Link className={styles.action} to="/admin/maintenance">
                    {t`Керувати обслуговуванням`}
                </Link>
                <button
                    type="button"
                    className={styles.action}
                    aria-disabled={busy}
                    aria-busy={busy || undefined}
                    onClick={() => {
                        if (!busy) {
                            void turnOff();
                        }
                    }}
                >
                    {t`Вимкнути обхід`}
                </button>
            </div>
        </section>
    );
}
