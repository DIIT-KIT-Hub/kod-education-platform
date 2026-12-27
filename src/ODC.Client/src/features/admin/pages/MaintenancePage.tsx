import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { CircleCheck, Info } from "lucide-react";
import { useRef, useState } from "react";
import { maintenanceLimitsQuery, openMaintenanceQuery } from "@/features/admin/api/maintenanceApi";
import { CurrentMaintenance, MaintenanceBypass } from "@/features/admin/components/CurrentMaintenance";
import styles from "@/features/admin/components/maintenance.module.css";
import { MaintenanceForm } from "@/features/admin/components/MaintenanceForm";
import { MaintenanceHistory } from "@/features/admin/components/MaintenanceHistory";
import { useServerNow } from "@/features/admin/hooks/useServerNow";
import { hasBegun, stageOf } from "@/features/admin/lib/maintenance";
import { revealTop } from "@/shared/lib/reveal";
import { useMaintenance } from "@/shared/maintenance";
import { useAdminCrumbs } from "@/shared/session/useAdminCrumbs";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonPage } from "@/shared/ui/Skeleton";

/** The operator's command with what it takes: the same in every language. */
const operatorCommand = "maintenance status | on | until | off";

/**
 * The maintenance of the whole cabinet for a platform administrator: what people see now, the plan of the next window or
 * the way to end the one under way, and the earlier ones.
 * @returns The page.
 */
export function MaintenancePage() {
    const { t } = useLingui();
    const crumbs = useAdminCrumbs();
    const { phase, bypass, serverNow } = useMaintenance();
    const latest = useQuery(openMaintenanceQuery);
    const limits = useQuery(maintenanceLimitsQuery);
    const now = useServerNow(serverNow, `${phase} ${latest.dataUpdatedAt}`);
    const [editing, setEditing] = useState<string | null>(null);
    const place = useRef<HTMLDivElement>(null);

    const plan = latest.data?.items.find((item) => stageOf(item, now) !== null);
    const stage = plan ? stageOf(plan, now) : null;

    /**
     * Closes the form and leads to what the cabinet is doing now: the pressed button is gone with the form.
     */
    function showCurrent(): void {
        setEditing(null);
        place.current?.focus({ preventScroll: true });
        revealTop(place.current);
    }

    return (
        <>
            <PageHeader
                title={t`Обслуговування`}
                subtitle={t`Планові роботи, на час яких кабінет закривається для змін або повністю, одразу в усіх організаціях.`}
                breadcrumbs={[...crumbs, { text: t`Обслуговування` }]}
            />
            <div className={layout.stackLg}>
                {latest.isPending && <SkeletonPage variant="form" header={false} />}
                {latest.data && (
                    <div ref={place} className={[layout.stackLg, styles.place].join(" ")} tabIndex={-1}>
                        {plan && stage ? (
                            <>
                                <CurrentMaintenance
                                    window={plan}
                                    stage={stage}
                                    now={now}
                                    editing={editing === plan.id}
                                    onEdit={() => setEditing(plan.id)}
                                    onEnded={showCurrent}
                                />
                                {hasBegun(plan, now) && <MaintenanceBypass active={bypass} />}
                            </>
                        ) : (
                            <Alert tone="outline" icon={CircleCheck}>
                                {t`Кабінет працює у звичайному режимі.`}
                            </Alert>
                        )}
                    </div>
                )}
                {latest.data && !plan && <MaintenanceForm key="new" window={null} limits={limits.data} now={now} onClose={showCurrent} />}
                {plan && editing === plan.id && (
                    <MaintenanceForm key={plan.id} window={plan} limits={limits.data} now={now} onClose={showCurrent} />
                )}
                <MaintenanceHistory now={now} />
                <Alert tone="outline" icon={Info}>
                    {t`Якщо цю сторінку не вдається відкрити, обслуговуванням керує оператор командою на сервері: ${operatorCommand}. Її описано в посібнику з розгортання.`}
                </Alert>
            </div>
        </>
    );
}
