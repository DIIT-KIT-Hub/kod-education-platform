import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { useParams } from "react-router";
import type { AcquaintanceSheetDto } from "@/shared/api/schema";
import { formatDateTime, formatDay, formatNumber } from "@/shared/i18n/format";
import { useViewParams } from "@/shared/lib/viewParams";
import { useOrganization } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Pagination } from "@/shared/ui/Pagination";
import { SkeletonList, SkeletonPage } from "@/shared/ui/Skeleton";
import { acquaintanceEntriesQuery, acquaintanceSheetQuery, type SheetFilters } from "@/features/documents/api/acquaintanceApi";
import { AcquaintanceTable } from "@/features/documents/components/AcquaintanceTable";
import { AcquaintanceTools } from "@/features/documents/components/AcquaintanceTools";
import { PaperFacts, PaperPage, PaperSection, PaperUnavailable } from "@/features/documents/components/PaperPage";
import { stateOf } from "@/features/documents/lib/recipients";
import styles from "./AcquaintanceSheetPage.module.css";

/**
 * The sheet of a round of acquaintance: the document, the numbers and everybody who was asked, a hundred to a page, made to
 * be printed; above it, on the screen only, what its keeper may do.
 * @returns The page.
 */
export function AcquaintanceSheetPage() {
    const { t } = useLingui();
    const { id = "", roundId = "" } = useParams();
    const sheet = useQuery(acquaintanceSheetQuery(id, roundId));

    if (sheet.isPending) {
        return <SkeletonPage />;
    }

    return sheet.isError ? (
        <PaperUnavailable title={t`Лист ознайомлення`} error={sheet.error} />
    ) : (
        <Sheet documentId={id} sheet={sheet.data} />
    );
}

/**
 * Props of {@link Sheet}.
 */
interface SheetProps {
    /** The document. */
    readonly documentId: string;
    /** The head of the sheet. */
    readonly sheet: AcquaintanceSheetDto;
}

/**
 * The loaded sheet.
 * @param props The props.
 * @returns The page.
 */
function Sheet({ documentId, sheet }: SheetProps) {
    const { t } = useLingui();
    const organization = useOrganization();
    const [params, setParams] = useViewParams();
    const { round } = sheet;
    const unitId = params.get("unit") ?? undefined;
    const filters: SheetFilters = { unitId, state: stateOf(params.get("state")) };
    const page = Math.max(1, Math.trunc(Number(params.get("page"))) || 1);
    const entries = useQuery(acquaintanceEntriesQuery(documentId, round.id, filters, page));
    const people = entries.data;
    const pages = people ? Math.max(1, Math.ceil(people.totalCount / people.pageSize)) : 1;
    const done = formatNumber(round.acknowledged);
    const all = formatNumber(round.recipients);
    const unitName = sheet.units.find((unit) => unit.id === unitId)?.name;
    const states = { Pending: t`Ще не ознайомилися`, Acknowledged: t`Ознайомилися` };

    /**
     * Shows other people, from the first page.
     * @param next The filters.
     */
    function filter(next: SheetFilters): void {
        const view = new URLSearchParams();
        if (next.unitId) {
            view.set("unit", next.unitId);
        }

        if (next.state) {
            view.set("state", next.state);
        }

        setParams(view);
    }

    return (
        <div className={layout.stackLg}>
            <PaperPage
                documentId={documentId}
                number={sheet.registrationNumber}
                title={t`Лист ознайомлення`}
                organization={organization?.name}
                lead={t`Ознайомлення працівників з електронним документом`}
                tools={<AcquaintanceTools documentId={documentId} sheet={sheet} filters={filters} onFilter={filter} />}
            >
                <PaperFacts
                    facts={[
                        [t`Реєстраційний номер`, sheet.registrationNumber],
                        [t`Назва`, sheet.title],
                        [t`Документ завершено`, sheet.completedAt && formatDateTime(sheet.completedAt)],
                        ["SHA-256", sheet.fileSha256, true],
                        [t`Кого ознайомлюють`, sheet.sources.join("; ")],
                        [t`Хто розпочав`, round.startedBy.fullName],
                        [t`Початок ознайомлення`, formatDateTime(round.startedAt)],
                        [t`Ознайомитися до`, round.dueAt && formatDay(round.dueAt)],
                        [t`Примітка`, round.note],
                        [t`Ознайомлення закрито`, round.closedAt && formatDateTime(round.closedAt)],
                        [t`Підсумок`, t`Ознайомилися ${done} з ${all}`],
                    ]}
                />
                <PaperSection title={t`Працівники`}>
                    {(unitName || filters.state) && (
                        <p>{[unitName, filters.state && states[filters.state]].filter(Boolean).join(" · ")}</p>
                    )}
                    {entries.isPending && <SkeletonList rows={5} media="none" />}
                    {people && people.items.length === 0 && <p>{t`Немає працівників за цими умовами.`}</p>}
                    {people && people.items.length > 0 && (
                        <AcquaintanceTable
                            documentId={documentId}
                            roundId={round.id}
                            entries={people.items}
                            signed={round.requiresSignature}
                        />
                    )}
                    {pages > 1 && <p>{t`Сторінка ${page} з ${pages}`}</p>}
                </PaperSection>
                {round.requiresSignature && (
                    <p>{t`Підпис засвідчує заяву працівника про ознайомлення. Він не є підписом самого документа.`}</p>
                )}
            </PaperPage>
            {people && pages > 1 && (
                <div className={[styles.screenOnly, layout.stackSm].join(" ")}>
                    <p className={[layout.textSm, layout.muted].join(" ")}>
                        {t`Друкується сторінка, яку Ви бачите. Увесь перелік одним файлом дає експорт.`}
                    </p>
                    <Pagination page={people.page} pageSize={people.pageSize} totalCount={people.totalCount} pageSizes={null} />
                </div>
            )}
        </div>
    );
}
