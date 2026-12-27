import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { FolderLock, LockOpen } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { CaseFileDetailsDto, LegalHoldDto } from "@/shared/api/schema";
import { formatDateTime } from "@/shared/i18n/format";
import { pageOf } from "@/shared/lib/pagedList";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { Pager } from "@/shared/ui/Pager";
import { toast } from "@/shared/ui/Toast";
import { caseFilesApi, refreshCaseFiles } from "@/features/casefiles/api/caseFilesApi";
import styles from "./CaseHolds.module.css";
import { ReasonDialog } from "./ReasonDialog";

/** How many holds are shown at a time. */
const pageSize = 10;

/**
 * Props of {@link CaseHolds}.
 */
export interface CaseHoldsProps {
    /** The case. */
    readonly caseFile: CaseFileDetailsDto;
}

/**
 * The holds that forbid the destruction of a case or of its documents: who placed them and why; whoever decides on destruction
 * places and lifts them.
 * @param props The props.
 * @returns The card.
 */
export function CaseHolds({ caseFile }: CaseHoldsProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [asking, setAsking] = useState(false);
    const [lifting, setLifting] = useState<string | null>(null);
    const [page, setPage] = useState(1);
    const { id, holds, canHold, state } = caseFile;
    const shown = pageOf(holds, page, pageSize);
    const canPlace = canHold && state !== "Destroying" && state !== "Destroyed";

    /**
     * Forbids the destruction of the case.
     * @param reason The reason.
     */
    async function place(reason: string): Promise<void> {
        await caseFilesApi.hold(id, reason);
        setAsking(false);
        toast(t`Знищення справи заборонено`);
        await refreshCaseFiles(queryClient);
    }

    /**
     * Lifts a hold after a confirmation.
     * @param hold The hold.
     */
    async function lift(hold: LegalHoldDto): Promise<void> {
        const agreed = await confirm({
            title: t`Зняти заборону на знищення?`,
            text: t`Коли заборон не залишиться, справу можна буде внести до акта про знищення.`,
            confirmText: t`Зняти заборону`,
            danger: true,
        });
        if (!agreed) {
            return;
        }

        setLifting(hold.id);
        try {
            await caseFilesApi.liftHold(hold.id);
            toast(t`Заборону на знищення знято`);
            await refreshCaseFiles(queryClient);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося зняти заборону. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setLifting(null);
        }
    }

    return (
        <Card
            title={t`Заборона на знищення`}
            actions={
                canPlace && (
                    <Button variant="secondary" size="sm" icon={FolderLock} onClick={() => setAsking(true)}>
                        {t`Заборонити знищення`}
                    </Button>
                )
            }
        >
            {holds.length === 0 ? (
                <p
                    className={layout.muted}
                >{t`Заборон немає. Заборона потрібна, коли документи стосуються спору, перевірки або запиту.`}</p>
            ) : (
                <ul className={styles.list}>
                    {shown.items.map((hold) => {
                        const number = hold.documentNumber;
                        const who = hold.placedByName;
                        const when = formatDateTime(hold.placedAt);
                        return (
                            <li key={hold.id} className={styles.hold}>
                                <div className={styles.body}>
                                    <span className={layout.strong}>{number ? t`Документ ${number}` : t`Уся справа`}</span>
                                    <span className={styles.reason}>{hold.reason}</span>
                                    <small className={layout.muted}>{t`${who}, ${when}`}</small>
                                </div>
                                {canHold && (
                                    <Button
                                        variant="ghost"
                                        size="sm"
                                        icon={LockOpen}
                                        busy={lifting === hold.id}
                                        disabled={lifting !== null}
                                        onClick={() => void lift(hold)}
                                    >
                                        {t`Зняти заборону`}
                                    </Button>
                                )}
                            </li>
                        );
                    })}
                </ul>
            )}
            <Pager page={shown.page} pageSize={pageSize} totalCount={shown.totalCount} onPage={setPage} />
            <ReasonDialog
                open={asking}
                title={t`Заборонити знищення справи?`}
                description={t`Поки заборона діє, жодного документа справи не знищать. Причину побачать ті, хто веде справи.`}
                action={t`Заборонити знищення`}
                icon={FolderLock}
                onClose={() => setAsking(false)}
                onConfirm={place}
            />
        </Card>
    );
}
