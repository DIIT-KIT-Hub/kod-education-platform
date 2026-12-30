import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { useParams } from "react-router";
import { isGone } from "@/shared/api/loadErrors";
import type { AcquaintanceSheetDto } from "@/shared/api/schema";
import { formatDateTime, formatDay, formatNumber } from "@/shared/i18n/format";
import { pageSizeOf, useViewParams } from "@/shared/lib/viewParams";
import { useOrganization } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { SkeletonList, SkeletonPage } from "@/shared/ui/Skeleton";
import {
    acquaintanceApi,
    acquaintanceEntriesQuery,
    acquaintanceSheetQuery,
    type SheetFilters,
} from "@/features/documents/api/acquaintanceApi";
import { AcquaintanceTable } from "@/features/documents/components/AcquaintanceTable";
import { AcquaintanceTools } from "@/features/documents/components/AcquaintanceTools";
import { PaperFacts, PaperPage, PaperSection, PaperUnavailable } from "@/features/documents/components/PaperPage";
import { stateOf } from "@/features/documents/lib/recipients";
import styles from "./AcquaintanceSheetPage.module.css";

/**
 * The sheet of a round of acquaintance: the document, the numbers and everybody who was asked, a table to sort and page,
 * made to be printed; above it, on the screen only, what its keeper may do.
 * @returns The page.
 */
export function AcquaintanceSheetPage() {
    const { t } = useLingui();
    const { id = "", roundId = "" } = useParams();
    const sheet = useQuery(acquaintanceSheetQuery(id, roundId));

    if (sheet.isPending) {
        return <SkeletonPage />;
    }

    // A reload that merely failed keeps the paper.
    return sheet.data === undefined || isGone(sheet.error) ? (
        <PaperUnavailable title={t`Лист ознайомлення`} error={sheet.error} />
    ) : (
        <Sheet documentId={id} sheet={sheet.data} />
    );
}

/**
 * The address of the sheet as a PDF: with the filters the page shows, so the paper holds the same people.
 * @param documentId The document.
 * @param roundId The round.
 * @param filters The unit and the state shown.
 * @returns The path under the API.
 */
function sheetPdf(documentId: string, roundId: string, filters: SheetFilters): string {
    const query = new URLSearchParams();
    if (filters.unitId) {
        query.set("unitId", filters.unitId);
    }

    if (filters.state) {
        query.set("state", filters.state);
    }

    const path = `/api/v1/documents/${documentId}/acquaintance/rounds/${roundId}/sheet.pdf`;
    return query.size > 0 ? `${path}?${query}` : path;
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
    const entries = useQuery(acquaintanceEntriesQuery(documentId, round.id, filters));
    const people = entries.data;
    const done = formatNumber(round.acknowledged);
    const all = formatNumber(round.recipients);
    const unitName = sheet.units.find((unit) => unit.id === unitId)?.name;
    const states = { Pending: t`Ще не ознайомилися`, Acknowledged: t`Ознайомилися` };

    /**
     * Shows other people, from the first page.
     * @param next The filters.
     */
    function filter(next: SheetFilters): void {
        // The order and the size of the page stay.
        const view = new URLSearchParams(params);
        view.delete("page");
        view.delete("unit");
        view.delete("state");
        if (next.unitId) {
            view.set("unit", next.unitId);
        }

        if (next.state) {
            view.set("state", next.state);
        }

        setParams(view, { replace: true });
    }

    return (
        <div className={layout.stackLg}>
            <PaperPage
                documentId={documentId}
                number={sheet.registrationNumber}
                title={t`Лист ознайомлення`}
                pdf={sheetPdf(documentId, round.id, filters)}
                order={() => acquaintanceApi.orderSheet(documentId, round.id, filters)}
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
                    {(unitName || filters.state) && <p>{[unitName, filters.state && states[filters.state]].filter(Boolean).join(" · ")}</p>}
                    {entries.isPending && <SkeletonList rows={5} media="none" />}
                    {people && (
                        <AcquaintanceTable documentId={documentId} roundId={round.id} entries={people} signed={round.requiresSignature} />
                    )}
                </PaperSection>
                {round.requiresSignature && (
                    <p>{t`Підпис засвідчує заяву працівника про ознайомлення. Він не є підписом самого документа.`}</p>
                )}
            </PaperPage>
            {people && people.length > pageSizeOf(params) && (
                <p className={[styles.screenOnly, layout.textSm, layout.muted].join(" ")}>
                    {t`Тут видно лише частину переліку. У PDF він є весь.`}
                </p>
            )}
        </div>
    );
}
