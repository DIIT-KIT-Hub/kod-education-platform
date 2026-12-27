import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { FolderInput, FolderLock, LockOpen } from "lucide-react";
import { useState } from "react";
import { Link } from "react-router";
import { describeError } from "@/shared/api/problem";
import { formatDateTime, formatDay } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { toast } from "@/shared/ui/Toast";
import { caseFilingApi, documentCaseQuery, refreshFiling } from "@/features/documents/api/caseFilingApi";
import styles from "./DocumentCase.module.css";
import { FileIntoCaseDialog } from "./FileIntoCaseDialog";
import { HoldDocumentDialog } from "./HoldDocumentDialog";
import { PagedItems } from "@/shared/ui/PagedItems";

/**
 * Props of {@link DocumentCase}.
 */
export interface DocumentCaseProps {
    /** The document. */
    readonly document: { readonly id: string; readonly title: string; readonly registrationNumber: string | null };
}

/**
 * The case a document lies in and what forbids its destruction; whoever keeps the cases puts it into one, whoever decides on
 * destruction places and lifts the holds.
 * @param props The props.
 * @returns The card; nothing for whom there is nothing to see or to do.
 */
export function DocumentCase({ document }: DocumentCaseProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const found = useQuery(documentCaseQuery(document.id));
    const [filing, setFiling] = useState(0);
    const [dialog, setDialog] = useState<"file" | "hold" | null>(null);
    const [lifting, setLifting] = useState<string | null>(null);
    if (!found.data) {
        return null;
    }

    const { caseFile, filedAt, isHeld, holds, canFile, canHold } = found.data;
    if (!caseFile && !canFile && !canHold && !isHeld) {
        return null;
    }

    const day = formatDay(filedAt);

    /**
     * Lifts a hold after a confirmation.
     * @param id The hold.
     */
    async function lift(id: string): Promise<void> {
        const agreed = await confirm({
            title: t`Зняти заборону на знищення?`,
            text: t`Коли заборон не залишиться, справу з документом можна буде внести до акта про знищення.`,
            confirmText: t`Зняти заборону`,
            danger: true,
        });
        if (!agreed) {
            return;
        }

        setLifting(id);
        try {
            await caseFilingApi.liftHold(id);
            toast(t`Заборону на знищення знято`);
            await refreshFiling(queryClient);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося зняти заборону. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setLifting(null);
        }
    }

    return (
        <Card
            title={t`Справа`}
            actions={
                <>
                    {canHold && (
                        <Button variant="ghost" size="sm" icon={FolderLock} onClick={() => setDialog("hold")}>
                            {t`Заборонити знищення`}
                        </Button>
                    )}
                    {canFile && (
                        <Button
                            variant="secondary"
                            size="sm"
                            icon={FolderInput}
                            onClick={() => {
                                setFiling(filing + 1);
                                setDialog("file");
                            }}
                        >
                            {caseFile ? t`Перемістити до іншої справи` : t`Покласти до справи`}
                        </Button>
                    )}
                </>
            }
        >
            <div className={layout.stack}>
                {caseFile ? (
                    <div className={styles.case}>
                        <Link className={layout.link} to={`/case-files/${caseFile.id}`}>
                            {caseFile.title}
                        </Link>
                        <small className={layout.muted}>
                            {`${caseFile.index} (${caseFile.year})`}
                            {filedAt && ` · ${t`покладено ${day}`}`}
                        </small>
                    </div>
                ) : (
                    <p className={layout.muted}>{t`Документ ще не покладено до справи.`}</p>
                )}
                {isHeld && <Badge tone="warning">{t`Знищення заборонено`}</Badge>}
                {holds.length > 0 && (
                    <PagedItems items={holds}>
                        {(shown) => (
                            <ul className={styles.holds} aria-label={t`Заборони на знищення`}>
                                {shown.map((hold) => {
                                    const who = hold.placedByName;
                                    const when = formatDateTime(hold.placedAt);
                                    return (
                                        <li key={hold.id} className={styles.hold}>
                                            <span className={styles.reason}>
                                                {hold.reason}
                                                <small className={layout.muted}>{t`${who}, ${when}`}</small>
                                            </span>
                                            {canHold && (
                                                <Button
                                                    variant="ghost"
                                                    size="sm"
                                                    icon={LockOpen}
                                                    busy={lifting === hold.id}
                                                    disabled={lifting !== null}
                                                    onClick={() => void lift(hold.id)}
                                                >
                                                    {t`Зняти заборону`}
                                                </Button>
                                            )}
                                        </li>
                                    );
                                })}
                            </ul>
                        )}
                    </PagedItems>
                )}
            </div>
            {filing > 0 && (
                <FileIntoCaseDialog key={filing} open={dialog === "file"} documents={[document]} onClose={() => setDialog(null)} />
            )}
            {canHold && <HoldDocumentDialog documentId={document.id} open={dialog === "hold"} onClose={() => setDialog(null)} />}
        </Card>
    );
}
