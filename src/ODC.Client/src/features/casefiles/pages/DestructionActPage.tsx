import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Ban, CircleX, Flame, FolderArchive, Stamp } from "lucide-react";
import { useState } from "react";
import { useParams } from "react-router";
import { ApiError, describeError } from "@/shared/api/problem";
import type { DestructionActCaseDto, DestructionActDto, DestructionApprover } from "@/shared/api/schema";
import { destructionActStateNames } from "@/shared/i18n/display";
import { formatDateTime, formatDay } from "@/shared/i18n/format";
import { momentOf } from "@/shared/lib/sorting";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { DataGrid, GridPrimary, type ListColumn } from "@/shared/ui/DataGrid";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { destructionActQuery, destructionActsApi, refreshDestructionActs } from "@/features/casefiles/api/destructionActsApi";
import { CaseMissing } from "@/features/casefiles/components/CaseMissing";
import { ExecuteActDialog } from "@/features/casefiles/components/ExecuteActDialog";
import { ReasonDialog } from "@/features/casefiles/components/ReasonDialog";
import { RetentionTerm } from "@/features/casefiles/components/RetentionTerm";
import { destructionActStateTones, retentionLength } from "@/features/casefiles/lib/caseFiles";
import styles from "./casefiles.module.css";

/**
 * An act of destruction: its cases, the two approvals, its execution and how far that went.
 * @returns The page.
 */
export function DestructionActPage() {
    const { id = "" } = useParams();
    const act = useQuery(destructionActQuery(id));
    if (act.isPending) {
        return <SkeletonPage />;
    }

    if (!act.data) {
        return <CaseMissing act error={act.error} />;
    }

    return <ActView key={act.data.id} act={act.data} />;
}

/**
 * Props of the parts of the page.
 */
interface ActProps {
    /** The act. */
    readonly act: DestructionActDto;
}

/**
 * The loaded act.
 * @param props The act.
 * @returns The view.
 */
function ActView({ act }: ActProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [running, setRunning] = useState<DestructionApprover | "cancel" | null>(null);
    const [dialog, setDialog] = useState<"refuse" | "execute" | null>(null);
    const { id, name, state } = act;
    const canApprove = act.canApproveAsExpert || act.canApproveAsHead;
    const documents = act.cases.reduce((sum, item) => sum + item.documentCount, 0);
    const left = act.cases.reduce((sum, item) => sum + item.remainingCount, 0);
    const destroyed = Math.max(0, documents - left);
    const until = formatDay(act.expiresAt);

    /**
     * Does an action on the act; when the act has changed meanwhile, the page shows it as it is now.
     * @param kind The action.
     * @param work The request.
     * @param done What to say afterwards.
     */
    async function run(kind: DestructionApprover | "cancel", work: () => Promise<unknown>, done: string): Promise<void> {
        setRunning(kind);
        try {
            await work();
            toast(done);
            await refreshDestructionActs(queryClient);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося виконати дію. Спробуйте ще раз.`), { tone: "error" });
            if (failure instanceof ApiError && failure.status === 409) {
                await refreshDestructionActs(queryClient);
            }
        } finally {
            setRunning(null);
        }
    }

    /**
     * Approves the act after a confirmation.
     * @param approver As whom.
     */
    async function approve(approver: DestructionApprover): Promise<void> {
        const agreed = await confirm({
            title: t`Погодити акт ${name}?`,
            text: t`Ви підтверджуєте, що документи цього акта можна знищити. Після двох погоджень акт можна виконати.`,
            confirmText: t`Погодити акт`,
        });
        if (agreed) {
            await run(approver, () => destructionActsApi.approve(id, approver), t`Акт погоджено`);
        }
    }

    /**
     * Cancels the act after a confirmation.
     */
    async function cancel(): Promise<void> {
        const agreed = await confirm({
            title: t`Скасувати акт ${name}?`,
            text: t`Документи залишаться, а справи можна буде внести до нового акта. Сам акт збережеться як скасований.`,
            confirmText: t`Скасувати акт`,
        });
        if (agreed) {
            await run("cancel", () => destructionActsApi.cancel(id), t`Акт скасовано`);
        }
    }

    /**
     * Refuses the act.
     * @param reason The reason.
     */
    async function refuse(reason: string): Promise<void> {
        await destructionActsApi.refuse(id, reason);
        setDialog(null);
        toast(t`Акт відхилено`);
        await refreshDestructionActs(queryClient);
    }

    /**
     * Begins the destruction.
     * @param number The typed number.
     */
    async function execute(number: string): Promise<void> {
        await destructionActsApi.execute(id, number);
        setDialog(null);
        toast(t`Знищення розпочато`);
        await refreshDestructionActs(queryClient);
    }

    return (
        <>
            <PageHeader
                title={t`Акт про знищення ${name}`}
                breadcrumbs={[
                    { text: t`Справи`, to: "/case-files" },
                    { text: t`Акти про знищення`, to: "/case-files/acts" },
                    { text: name },
                ]}
                actions={
                    <>
                        {act.canCancel && (
                            <Button
                                variant="secondary"
                                icon={Ban}
                                busy={running === "cancel"}
                                disabled={running !== null}
                                onClick={() => void cancel()}
                            >
                                {t`Скасувати акт`}
                            </Button>
                        )}
                        {canApprove && (
                            <Button variant="dangerQuiet" icon={CircleX} disabled={running !== null} onClick={() => setDialog("refuse")}>
                                {t`Відхилити акт`}
                            </Button>
                        )}
                        {act.canExecute && (
                            <Button variant="dangerQuiet" icon={Flame} disabled={running !== null} onClick={() => setDialog("execute")}>
                                {t`Знищити документи`}
                            </Button>
                        )}
                    </>
                }
            >
                <Badge tone={destructionActStateTones[state]}>{t(destructionActStateNames[state])}</Badge>
            </PageHeader>

            <div className={layout.stackLg}>
                {state === "Executing" && (
                    <Alert tone="danger" title={t`Документи знищуються`}>
                        <span role="status">{t`Знищено ${destroyed} з ${documents}. Цю сторінку можна закрити: робота триватиме.`}</span>
                    </Alert>
                )}
                {state === "Approved" && (
                    <Alert title={t`Акт погоджено двома людьми`}>
                        {t`Виконати його може той, хто склав акт, або керівник, який його погодив. Погодження діє до ${until}.`}
                    </Alert>
                )}

                <Card title={t`Погодження`}>
                    <div className={styles.approvals}>
                        <Approval
                            title={t`Експерт`}
                            hint={t`Перевіряє, що строки минули й документи більше не потрібні.`}
                            name={act.expertName}
                            moment={act.expertApprovedAt}
                            can={act.canApproveAsExpert}
                            action={t`Погодити як експерт`}
                            busy={running === "Expert"}
                            disabled={running !== null}
                            onApprove={() => void approve("Expert")}
                        />
                        <Approval
                            title={t`Керівник`}
                            hint={t`Вирішує, чи можна знищити документи.`}
                            name={act.headName}
                            moment={act.headApprovedAt}
                            can={act.canApproveAsHead}
                            action={t`Погодити як керівник`}
                            busy={running === "Head"}
                            disabled={running !== null}
                            onApprove={() => void approve("Head")}
                        />
                    </div>
                </Card>

                <Card title={t`Відомості`}>
                    <ActFacts act={act} />
                </Card>

                <Card title={t`Справи акта`}>
                    <ActCases act={act} />
                </Card>
            </div>

            <ReasonDialog
                open={dialog === "refuse"}
                title={t`Відхилити акт ${name}?`}
                description={t`Документи залишаться, а справи можна буде внести до нового акта. Причину побачать усі, хто бачить акт.`}
                action={t`Відхилити акт`}
                icon={CircleX}
                danger
                onClose={() => setDialog(null)}
                onConfirm={refuse}
            />
            {act.canExecute && (
                <ExecuteActDialog act={act} open={dialog === "execute"} onClose={() => setDialog(null)} onExecute={execute} />
            )}
        </>
    );
}

/**
 * Props of {@link Approval}.
 */
interface ApprovalProps {
    /** Who approves. */
    readonly title: string;
    /** What they answer for. */
    readonly hint: string;
    /** Who approved. */
    readonly name: string | null;
    /** When. */
    readonly moment: string | null;
    /** Whether the person may approve so now. */
    readonly can: boolean;
    /** The button. */
    readonly action: string;
    /** Whether the approval is being sent. */
    readonly busy: boolean;
    /** Whether another action is under way. */
    readonly disabled: boolean;
    /** Approves. */
    readonly onApprove: () => void;
}

/**
 * One of the two approvals: who gave it, or the button that gives it.
 * @param props The props.
 * @returns The block.
 */
function Approval({ title, hint, name, moment, can, action, busy, disabled, onApprove }: ApprovalProps) {
    const { t } = useLingui();
    return (
        <section className={styles.approval} aria-label={title}>
            <h3 className={styles.approvalTitle}>{title}</h3>
            {name ? (
                <>
                    <Badge tone="success">{t`Погоджено`}</Badge>
                    <span>{name}</span>
                    <small className={layout.muted}>{formatDateTime(moment)}</small>
                </>
            ) : (
                <>
                    <p className={layout.muted}>{hint}</p>
                    {can ? (
                        <Button size="sm" icon={Stamp} busy={busy} disabled={disabled} onClick={onApprove}>
                            {action}
                        </Button>
                    ) : (
                        <Badge tone="dashed">{t`Ще не погоджено`}</Badge>
                    )}
                </>
            )}
        </section>
    );
}

/**
 * Who did what with the act and when.
 * @param props The act.
 * @returns The list.
 */
function ActFacts({ act }: ActProps) {
    const { t } = useLingui();

    /**
     * Joins a moment with the person.
     * @param moment The moment.
     * @param person The person.
     * @returns The words, or null while it has not happened.
     */
    function when(moment: string | null, person: string | null): string | null {
        return moment && [formatDateTime(moment), person].filter(Boolean).join(", ");
    }

    return (
        <DescriptionList
            items={[
                [t`Складено`, when(act.preparedAt, act.preparedByName)],
                [t`Примітка`, act.note && <span className={styles.text}>{act.note}</span>],
                [act.state === "Refused" ? t`Відхилено` : t`Скасовано`, when(act.endedAt, act.endedByName)],
                [t`Причина відмови`, act.refusalReason && <span className={styles.text}>{act.refusalReason}</span>],
                [t`Знищення розпочато`, when(act.executionStartedAt, act.executedByName)],
                [t`Знищення завершено`, act.executedAt && formatDateTime(act.executedAt)],
            ]}
        />
    );
}

/**
 * The cases of an act as they were when it was drawn up.
 * @param props The act.
 * @returns The table.
 */
function ActCases({ act }: ActProps) {
    const { t } = useLingui();
    const columns: ListColumn<DestructionActCaseDto>[] = [
        {
            key: "title",
            title: t`Справа`,
            sortValue: (item) => item.title,
            primary: true,
            render: (item) => (
                <GridPrimary to={`/case-files/${item.caseFileId}`} secondary={item.scheduleReference}>
                    {item.title}
                </GridPrimary>
            ),
        },
        { key: "index", title: t`Індекс`, sortValue: (item) => item.index, numeric: true, render: (item) => item.index },
        { key: "year", title: t`Рік`, sortValue: (item) => item.year, numeric: true, render: (item) => item.year },
        {
            key: "retention",
            title: t`Строк зберігання`,
            sortValue: (item) => retentionLength(item.retentionKind, item.retentionYears),
            render: (item) => <RetentionTerm kind={item.retentionKind} years={item.retentionYears} />,
        },
        {
            key: "until",
            title: t`Зберігали до`,
            sortValue: (item) => momentOf(item.retainUntil),
            render: (item) => formatDay(item.retainUntil),
        },
        {
            key: "documents",
            title: t`Документів`,
            sortValue: (item) => item.documentCount,
            end: true,
            render: (item) => item.documentCount,
        },
        {
            key: "state",
            title: t`Статус`,
            // The destroyed ones by the day, then those under a hold; nothing to say of the others.
            sortValue: (item) => momentOf(item.destroyedAt) ?? (item.isHeld ? Number.MAX_SAFE_INTEGER : null),
            render: (item) => {
                const day = formatDay(item.destroyedAt);
                if (item.destroyedAt) {
                    return <Badge tone="dashed">{t`Знищено ${day}`}</Badge>;
                }

                return item.isHeld ? <Badge tone="warning">{t`Знищення заборонено`}</Badge> : "—";
            },
        },
    ];

    return (
        <DataGrid
            columns={columns}
            rows={act.cases}
            rowKey={(item) => item.caseFileId}
            caption={t`Справи акта`}
            emptyIcon={FolderArchive}
            emptyTitle={t`Справ немає`}
        />
    );
}
