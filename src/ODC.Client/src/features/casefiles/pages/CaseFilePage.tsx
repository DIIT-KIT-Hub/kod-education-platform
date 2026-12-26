import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Download, FileText, FolderCheck, PackageCheck, Pencil } from "lucide-react";
import { useState } from "react";
import { Link, useParams } from "react-router";
import { isRefusal } from "@/shared/api/loadErrors";
import { describeError } from "@/shared/api/problem";
import type { CaseFileDetailsDto } from "@/shared/api/schema";
import { caseFileStateNames } from "@/shared/i18n/display";
import { formatDateTime, formatDay } from "@/shared/i18n/format";
import { downloadFile } from "@/shared/lib/download";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Badge } from "@/shared/ui/Badge";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { caseArchiveUrl, caseFileQuery, caseFilesApi, refreshCaseFiles } from "@/features/casefiles/api/caseFilesApi";
import { CaseEvidence } from "@/features/casefiles/components/CaseEvidence";
import { CaseHolds } from "@/features/casefiles/components/CaseHolds";
import { CaseInventory } from "@/features/casefiles/components/CaseInventory";
import { CaseMissing } from "@/features/casefiles/components/CaseMissing";
import { RetentionTerm } from "@/features/casefiles/components/RetentionTerm";
import { caseFileStateTones } from "@/features/casefiles/lib/caseFiles";
import styles from "./casefiles.module.css";

/**
 * A case: how long it is kept, its inventory and holds, closing it and its transfer to the archive.
 * @returns The page.
 */
export function CaseFilePage() {
    const { id = "" } = useParams();
    const caseFile = useQuery(caseFileQuery(id));
    if (caseFile.isPending) {
        return <SkeletonPage />;
    }

    // A refresh that merely failed keeps what is shown; a refusal means the item is gone or no longer the person's.
    if (!caseFile.data || isRefusal(caseFile.error)) {
        return <CaseMissing error={caseFile.error} />;
    }

    return <CaseView key={caseFile.data.id} caseFile={caseFile.data} />;
}

/**
 * Props of the parts of the page.
 */
interface CaseProps {
    /** The case. */
    readonly caseFile: CaseFileDetailsDto;
}

/**
 * The loaded case.
 * @param props The case.
 * @returns The view.
 */
function CaseView({ caseFile }: CaseProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [running, setRunning] = useState<"close" | "transfer" | "download" | null>(null);
    const { id, index, year, state, canKeep, canHold } = caseFile;
    const kept = state === "Closed" || state === "Transferred";

    /**
     * Closes the case after a confirmation: its retention period begins.
     */
    async function close(): Promise<void> {
        const agreed = await confirm({
            title: t`Закрити справу?`,
            text: t`До закритої справи не можна додати документи, а її відомості не змінюються. Відкрити її знову не можна.`,
            confirmText: t`Закрити справу`,
        });
        if (!agreed) {
            return;
        }

        setRunning("close");
        try {
            await caseFilesApi.close(id);
            toast(t`Справу закрито`);
            await refreshCaseFiles(queryClient);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося закрити справу. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setRunning(null);
        }
    }

    /**
     * Records the transfer of the case to the archive after a confirmation.
     */
    async function transfer(): Promise<void> {
        const agreed = await confirm({
            title: t`Позначити справу переданою до архіву?`,
            text: t`Спершу завантажте архівний пакет і передайте його архіву. Документи залишаться в кабінеті, але внести справу до акта про знищення вже не можна.`,
            confirmText: t`Позначити переданою`,
        });
        if (!agreed) {
            return;
        }

        setRunning("transfer");
        try {
            await caseFilesApi.transfer(id);
            toast(t`Справу позначено переданою до архіву`);
            await refreshCaseFiles(queryClient);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося змінити статус справи. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setRunning(null);
        }
    }

    /**
     * Downloads the archive package.
     */
    async function download(): Promise<void> {
        setRunning("download");
        try {
            const name = await downloadFile(caseArchiveUrl(id), "case-file.zip");
            toast(t`Файл ${name} завантажено.`);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося завантажити архівний пакет. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setRunning(null);
        }
    }

    return (
        <>
            <PageHeader
                title={caseFile.title}
                breadcrumbs={[{ text: t`Справи`, to: "/case-files" }, { text: index }]}
                actions={
                    canKeep && (
                        <>
                            {state === "Open" && (
                                <>
                                    <Button
                                        variant="secondary"
                                        icon={FolderCheck}
                                        busy={running === "close"}
                                        disabled={running !== null}
                                        onClick={() => void close()}
                                    >
                                        {t`Закрити справу`}
                                    </Button>
                                    <ButtonLink to={`/case-files/${id}/edit`} icon={Pencil}>
                                        {t`Редагувати`}
                                    </ButtonLink>
                                </>
                            )}
                            {state === "Closed" && caseFile.actId === null && (
                                <Button
                                    variant="secondary"
                                    icon={PackageCheck}
                                    busy={running === "transfer"}
                                    disabled={running !== null}
                                    onClick={() => void transfer()}
                                >
                                    {t`Передано до архіву`}
                                </Button>
                            )}
                            {kept && (
                                <Button
                                    icon={Download}
                                    busy={running === "download"}
                                    disabled={running !== null}
                                    onClick={() => void download()}
                                >
                                    {t`Завантажити архівний пакет`}
                                </Button>
                            )}
                        </>
                    )
                }
            >
                <div className={layout.cluster}>
                    <Badge tone={caseFileStateTones[state]}>{t(caseFileStateNames[state])}</Badge>
                    {caseFile.isHeld && <Badge tone="warning">{t`Знищення заборонено`}</Badge>}
                    {caseFile.hasExpired && state === "Closed" && <Badge tone="outline">{t`Строк зберігання минув`}</Badge>}
                </div>
            </PageHeader>

            <div className={layout.stackLg}>
                {state === "Destroying" && (
                    <Alert tone="danger" title={t`Документи справи знищуються`}>
                        {t`Знищення розпочато за погодженим актом. Його не можна зупинити або скасувати.`}
                    </Alert>
                )}
                <Card
                    title={t`Відомості`}
                    actions={
                        state !== "Destroyed" && (
                            <ButtonLink to={`/documents?scope=Accessible&case=${id}`} variant="secondary" size="sm" icon={FileText}>
                                {t`Документи в реєстрі`}
                            </ButtonLink>
                        )
                    }
                >
                    <CaseFacts caseFile={caseFile} year={year} />
                </Card>
                {(canKeep || canHold) && (
                    <>
                        <CaseHolds caseFile={caseFile} />
                        {canKeep && kept && <CaseEvidence id={id} />}
                        <CaseInventory id={id} />
                    </>
                )}
            </div>
        </>
    );
}

/**
 * What is known of a case.
 * @param props The case and its year.
 * @returns The list.
 */
function CaseFacts({ caseFile, year }: CaseProps & { readonly year: number }) {
    const { t } = useLingui();
    const { actId, actName, closedByName, transferredByName } = caseFile;
    return (
        <DescriptionList
            items={[
                [t`Індекс`, <span className={layout.mono}>{caseFile.index}</span>],
                [t`Рік`, year],
                [t`Підрозділ`, caseFile.unitName],
                [t`Документів`, String(caseFile.documentCount)],
                [t`Строк зберігання`, <RetentionTerm kind={caseFile.retentionKind} years={caseFile.retentionYears} />],
                [t`Стаття переліку`, caseFile.scheduleReference],
                [t`Зберігати до`, caseFile.retainUntil && formatDay(caseFile.retainUntil)],
                [t`Закрито`, caseFile.closedAt && [formatDateTime(caseFile.closedAt), closedByName].filter(Boolean).join(", ")],
                [
                    t`Передано до архіву`,
                    caseFile.transferredAt && [formatDateTime(caseFile.transferredAt), transferredByName].filter(Boolean).join(", "),
                ],
                [
                    t`Акт про знищення`,
                    actId && (
                        <Link className={layout.link} to={`/case-files/acts/${actId}`}>
                            {actName}
                        </Link>
                    ),
                ],
                [t`Знищено`, caseFile.destroyedAt && formatDateTime(caseFile.destroyedAt)],
                [t`Примітки`, caseFile.notes && <span className={styles.text}>{caseFile.notes}</span>],
            ]}
        />
    );
}
