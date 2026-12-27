import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { CircleCheck, Pencil, ShieldCheck, ShieldOff, TriangleAlert, X } from "lucide-react";
import { useState } from "react";
import { maintenanceApi, refreshMaintenance, type MaintenanceWindowDto } from "@/features/admin/api/maintenanceApi";
import { distanceText, hasBegun, isPastEnd, type WindowStage } from "@/features/admin/lib/maintenance";
import { describeError } from "@/shared/api/problem";
import { maintenanceModeNames } from "@/shared/i18n/display";
import { formatDateTime } from "@/shared/i18n/format";
import { finallyDo } from "@/shared/lib/finallyDo";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { toast } from "@/shared/ui/Toast";

/**
 * Props of {@link CurrentMaintenance}.
 */
export interface CurrentMaintenanceProps {
    /** The open window. */
    readonly window: MaintenanceWindowDto;
    /** Where it stands. */
    readonly stage: WindowStage;
    /** The server's time. */
    readonly now: Date;
    /** Whether its form is open: it then holds the main button of the page. */
    readonly editing: boolean;
    /** Opens the form. */
    readonly onEdit: () => void;
    /** Called when the window has ended. */
    readonly onEnded: () => void;
}

/**
 * The open window: what people see now, its plan, and the way to change or end it.
 * @param props The props.
 * @returns The card.
 */
export function CurrentMaintenance({ window: plan, stage, now, editing, onEdit, onEnded }: CurrentMaintenanceProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [busy, setBusy] = useState(false);
    const begun = hasBegun(plan, now);
    const starts = distanceText(new Date(plan.startsAt), now);
    const ends = distanceText(new Date(plan.endsAt), now);
    const announced = formatDateTime(plan.announcedFrom);
    const createdBy = plan.createdBy ?? t`оператор сервера`;
    const titles: Record<WindowStage, string> = {
        Planned: t`Обслуговування заплановано`,
        Announced: t`Обслуговування заплановано`,
        ReadOnly: t`Кабінет працює лише на читання`,
        Full: t`Кабінет закрито на обслуговування`,
    };
    const seen: Record<WindowStage, string> = {
        Planned: t`Початок ${starts}. Люди ще не бачать попередження.`,
        Announced: t`Початок ${starts}. Попередження вже бачать усі, а кабінет працює як звичайно.`,
        ReadOnly: t`Люди можуть читати, завантажувати й перевіряти документи, але нічого не можуть змінити. Про це каже смуга на кожній сторінці.`,
        Full: t`Замість кабінету люди бачать сторінку обслуговування. Увійти можна, але працювати — лише в обхід.`,
    };

    /**
     * Ends the window, or cancels one that has not begun, after a question.
     */
    async function end(): Promise<void> {
        const isSure = await confirm(
            begun
                ? {
                      title: t`Завершити обслуговування?`,
                      text: t`Кабінет одразу запрацює для всіх як звичайно.`,
                      confirmText: t`Завершити обслуговування`,
                  }
                : {
                      title: t`Скасувати обслуговування?`,
                      text: t`Кабінет працюватиме як звичайно, а попередження зникне.`,
                      confirmText: t`Скасувати обслуговування`,
                      danger: true,
                  },
        );
        if (!isSure) {
            return;
        }

        setBusy(true);
        const isEnded = await finallyDo(
            () =>
                maintenanceApi.end(plan.id).then(
                    () => true,
                    (failure: unknown) => {
                        toast(describeError(failure, t`Не вдалося завершити обслуговування. Спробуйте ще раз.`), { tone: "error" });
                        return false;
                    },
                ),
            () => setBusy(false),
        );
        if (isEnded) {
            toast(begun ? t`Обслуговування завершено` : t`Обслуговування скасовано`);
        }

        // After a refusal too: somebody else may have ended it.
        await refreshMaintenance(queryClient);
        if (isEnded) {
            onEnded();
        }
    }

    return (
        <Card title={titles[stage]} subtitle={seen[stage]}>
            <div className={layout.stack}>
                {isPastEnd(plan, now) && (
                    <Alert tone="danger" icon={TriangleAlert} title={t`Обслуговування триває довше, ніж планували`}>
                        {t`Плановий кінець минув ${ends}. Завершіть обслуговування або вкажіть новий час, щоб люди знали, коли повернутися.`}
                    </Alert>
                )}
                <DescriptionList
                    items={[
                        [t`Режим`, t(maintenanceModeNames[plan.mode])],
                        [t({ message: "Початок", context: "maintenance" }), formatDateTime(plan.startsAt)],
                        [t`Плановий кінець`, formatDateTime(plan.endsAt)],
                        [t`Попередження`, stage === "Planned" ? t`З'явиться ${announced}` : t`Показано з ${announced}`],
                        [
                            t({ message: "Завершення", context: "maintenance" }),
                            plan.endsAutomatically ? t`Автоматично в плановий час` : t`Завершує адміністратор або оператор`,
                        ],
                        [t`Повідомлення українською`, plan.messageUk ?? t`Стандартний текст`],
                        [t`Повідомлення англійською`, plan.messageEn ? <span lang="en">{plan.messageEn}</span> : t`Стандартний текст`],
                        [t`Хто запланував`, createdBy],
                    ]}
                />
                <div className={layout.cluster}>
                    {begun && (
                        <Button variant={editing ? "secondary" : "primary"} icon={CircleCheck} busy={busy} onClick={() => void end()}>
                            {t`Завершити обслуговування`}
                        </Button>
                    )}
                    <Button variant="secondary" icon={Pencil} disabled={busy || editing} onClick={onEdit}>
                        {t`Змінити`}
                    </Button>
                    {!begun && (
                        <Button variant="dangerQuiet" icon={X} busy={busy} onClick={() => void end()}>
                            {t`Скасувати обслуговування`}
                        </Button>
                    )}
                </div>
            </div>
        </Card>
    );
}

/**
 * Props of {@link MaintenanceBypass}.
 */
export interface MaintenanceBypassProps {
    /** Whether the bypass of this sign-in is on. */
    readonly active: boolean;
}

/**
 * The bypass: lets the administrator work in the cabinet while it is closed to the others.
 * @param props The props.
 * @returns The card.
 */
export function MaintenanceBypass({ active }: MaintenanceBypassProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [busy, setBusy] = useState(false);

    /**
     * Turns the bypass on or off.
     */
    async function change(): Promise<void> {
        setBusy(true);
        const isDone = await finallyDo(
            () =>
                (active ? maintenanceApi.endBypass() : maintenanceApi.beginBypass()).then(
                    () => true,
                    (failure: unknown) => {
                        toast(describeError(failure, t`Не вдалося змінити обхід. Спробуйте ще раз.`), { tone: "error" });
                        return false;
                    },
                ),
            () => setBusy(false),
        );
        if (isDone) {
            toast(active ? t`Обхід вимкнено` : t`Обхід увімкнено`);
        }

        await refreshMaintenance(queryClient);
    }

    return (
        <Card
            title={active ? t`Ви працюєте в обхід обслуговування` : t`Робота в обхід`}
            subtitle={
                active
                    ? t`Для Вас кабінет працює як звичайно, для інших — ні. Усе, що Ви зміните, збережеться.`
                    : t`Дає Вам працювати, поки кабінет недоступний іншим: наприклад, перевірити його перед відкриттям.`
            }
        >
            <div className={layout.stack}>
                <p className={[layout.muted, layout.textSm].join(" ")}>
                    {t`Обхід діє лише для цього входу, вимикається разом з обслуговуванням і записується в журнал аудиту.`}
                </p>
                <div className={layout.cluster}>
                    <Button variant="secondary" icon={active ? ShieldOff : ShieldCheck} busy={busy} onClick={() => void change()}>
                        {active ? t`Вимкнути обхід` : t`Працювати в обхід`}
                    </Button>
                </div>
            </div>
        </Card>
    );
}
