import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import {
    Archive,
    ArchiveRestore,
    Award,
    Ban,
    BookMarked,
    CalendarClock,
    CircleCheck,
    ClipboardCheck,
    ClipboardList,
    ClipboardPen,
    ClipboardX,
    Eraser,
    Eye,
    FileInput,
    FileCheck2,
    FilePlus,
    FileUp,
    FileX2,
    Hourglass,
    Pencil,
    Route,
    ScrollText,
    Send,
    Signature,
    SkipForward,
    ThumbsUp,
    Undo2,
    UserCog,
    type LucideIcon,
} from "lucide-react";
import { useState } from "react";
import { isGone } from "@/shared/api/loadErrors";
import type { DocumentHistoryEventDto, DocumentHistoryEventType } from "@/shared/api/schema";
import { annulmentReasonNames } from "@/shared/i18n/display";
import { formatAgo, formatDateTime, formatDay } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { Icon } from "@/shared/ui/Icon";
import { PersonName } from "@/shared/ui/PersonName";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { Timeline, TimelineItem } from "@/shared/ui/Timeline";
import { documentHistoryQuery } from "@/features/documents/api/documentCardApi";
import { ActedFor } from "./ActedFor";
import styles from "./DocumentCard.module.css";

/** How many events a long history shows before it is unfolded. */
const visibleEvents = 5;

/** The events: what they say and their pictures. */
const events: Record<DocumentHistoryEventType, { readonly title: MessageDescriptor; readonly icon: LucideIcon }> = {
    Created: { title: msg({ message: "Документ створено", context: "document-history" }), icon: FilePlus },
    DetailsChanged: { title: msg({ message: "Відомості змінено", context: "document-history" }), icon: Pencil },
    FileReplaced: { title: msg({ message: "Файл замінено", context: "document-history" }), icon: FileUp },
    RouteChanged: { title: msg({ message: "Маршрут змінено", context: "document-history" }), icon: Route },
    SignaturesAnnulled: { title: msg({ message: "Підписи анульовано", context: "document-history" }), icon: Eraser },
    Sent: { title: msg({ message: "Надіслано за маршрутом", context: "document-history" }), icon: Send },
    Signed: { title: msg({ message: "Підписано", context: "document-history" }), icon: Signature },
    Sealed: { title: msg({ message: "Накладено печатку організації", context: "document-history" }), icon: Award },
    Refused: { title: msg({ message: "Відмовлено", context: "document-history" }), icon: Ban },
    Withdrawn: { title: msg({ message: "Документ відкликано", context: "document-history" }), icon: Undo2 },
    Completed: { title: msg({ message: "Маршрут завершено", context: "document-history" }), icon: CircleCheck },
    Archived: { title: msg({ message: "Переміщено в архів", context: "document-history" }), icon: Archive },
    Restored: { title: msg({ message: "Повернуто з архіву", context: "document-history" }), icon: ArchiveRestore },
    Approved: { title: msg({ message: "Погоджено", context: "document-history" }), icon: ThumbsUp },
    Acknowledged: { title: msg({ message: "Ознайомлено", context: "document-history" }), icon: Eye },
    DeadlineMoved: { title: msg({ message: "Строк змінено", context: "document-history" }), icon: CalendarClock },
    Reassigned: { title: msg({ message: "Учасника замінено", context: "document-history" }), icon: UserCog },
    Imported: { title: msg({ message: "Документ імпортовано", context: "document-history" }), icon: FileInput },
    ResolutionCreated: { title: msg({ message: "Дано доручення", context: "document-history" }), icon: ClipboardList },
    ResolutionDelegated: { title: msg({ message: "Доручення передано далі", context: "document-history" }), icon: ClipboardList },
    ResolutionReported: { title: msg({ message: "Відзвітовано за дорученням", context: "document-history" }), icon: ClipboardPen },
    ResolutionAccepted: { title: msg({ message: "Звіт за дорученням прийнято", context: "document-history" }), icon: ClipboardCheck },
    ResolutionReturned: { title: msg({ message: "Звіт за дорученням повернуто", context: "document-history" }), icon: ClipboardX },
    ResolutionCancelled: { title: msg({ message: "Доручення скасовано", context: "document-history" }), icon: ClipboardX },
    ResolutionSigned: { title: msg({ message: "Доручення підписано", context: "document-history" }), icon: Signature },
    ResolutionDueMoved: { title: msg({ message: "Строк доручення змінено", context: "document-history" }), icon: CalendarClock },
    ResolutionControlChanged: { title: msg({ message: "Контроль доручення змінено", context: "document-history" }), icon: Eye },
    ResolutionAssigneesChanged: { title: msg({ message: "Виконавців доручення змінено", context: "document-history" }), icon: UserCog },
    AnnulmentStarted: { title: msg({ message: "Розпочато анулювання за згодою сторін", context: "document-history" }), icon: Hourglass },
    AnnulmentDeclined: { title: msg({ message: "Анулювання не відбулося", context: "document-history" }), icon: Undo2 },
    Annulled: { title: msg({ message: "Документ анульовано за згодою сторін", context: "document-history" }), icon: FileX2 },
    Registered: { title: msg({ message: "Зареєстровано в журналі", context: "document-history" }), icon: BookMarked },
    ContractTermsChanged: { title: msg({ message: "Умови договору змінено", context: "document-history" }), icon: ScrollText },
    StageSkipped: { title: msg({ message: "Етап пропущено", context: "document-history" }), icon: SkipForward },
    ContractClosed: {
        title: msg({ message: "Договір позначено виконаним або розірваним", context: "document-history" }),
        icon: FileCheck2,
    },
};

/**
 * What happened to a document, the newest first; a long history shows its latest events until it is unfolded.
 * @param props The document.
 * @returns The card.
 */
export function DocumentHistory({ documentId }: { readonly documentId: string }) {
    const { t } = useLingui();
    const history = useQuery(documentHistoryQuery(documentId));
    const [whole, setWhole] = useState(false);

    // The reason of a failure is a toast (the query cache); a reload that failed keeps the history already shown.
    const lost = history.isError && (history.data === undefined || isGone(history.error));
    if (lost || history.data?.events.length === 0) {
        return null;
    }

    const all = history.data?.events ?? [];
    const count = all.length;
    const long = count > visibleEvents + 1;
    const shown = whole || !long ? all : all.slice(0, visibleEvents);

    return (
        <Card
            title={t`Історія`}
            subtitle={
                history.data && !history.data.isWhole
                    ? t`Надсилання, рішення учасників і завершення маршруту, відколи Вас до нього додано.`
                    : t`Що й коли відбувалося з документом. Спочатку найновіше.`
            }
        >
            {history.isPending && <SkeletonList rows={3} media="icon" />}
            {count > 0 && (
                <Timeline>
                    {shown.map((event, index) => (
                        <HistoryItem
                            key={`${event.type}-${event.moment}-${event.actor?.id ?? index}-${event.signaturesCount ?? 0}`}
                            event={event}
                        />
                    ))}
                </Timeline>
            )}
            {long && (
                <Button variant="ghost" size="sm" className={styles.unfold} aria-expanded={whole} onClick={() => setWhole(!whole)}>
                    {whole ? t`Показати лише останні події` : t`Показати всю історію (${count})`}
                </Button>
            )}
            {history.data?.isTruncated && (whole || !long) && (
                <p className={[layout.textSm, layout.muted].join(" ")}>{t`Найраніші зміни не показано: подій забагато.`}</p>
            )}
        </Card>
    );
}

/**
 * An event of the history.
 * @param props The event.
 * @returns The step.
 */
function HistoryItem({ event }: { readonly event: DocumentHistoryEventDto }) {
    const { t } = useLingui();
    const { title, icon } = events[event.type];
    // How many signatures were annulled; of a skipped stage its number.
    const count = event.signaturesCount;
    const reason = event.reason ? t(annulmentReasonNames[event.reason]) : event.note;
    const day = event.dueAt ? formatDay(event.dueAt) : null;
    const { actor, onBehalfOf, replacedBy } = event;

    return (
        <TimelineItem state={event.type === "Refused" ? "failed" : "done"} marker={<Icon icon={icon} size="sm" />}>
            <div className={layout.stackSm}>
                <span className={layout.strong}>{count ? `${t(title)}: ${count}` : t(title)}</span>
                {day && <span className={layout.textSm}>{t`Новий строк: до ${day}`}</span>}
                {reason && <span className={[layout.textSm, styles.text].join(" ")}>{t`Причина: ${reason}`}</span>}
                {onBehalfOf && replacedBy && <span className={layout.textSm}>{t`Було: ${onBehalfOf}. Стало: ${replacedBy}`}</span>}
                {actor && <PersonName name={actor.fullName} photoId={actor.photoId} meta={event.position} />}
                {actor && onBehalfOf && !replacedBy && <ActedFor actor={actor.fullName} absent={onBehalfOf} />}
                <Moment value={event.moment} />
            </div>
        </TimelineItem>
    );
}

/**
 * A moment as people say it, with the exact one beside it once they differ.
 * @param props The moment.
 * @returns The time.
 */
function Moment({ value }: { readonly value: string }) {
    const ago = formatAgo(value);
    const exact = formatDateTime(value);
    return (
        <time dateTime={value} className={[layout.textXs, layout.muted].join(" ")}>
            {ago === exact ? exact : `${ago} · ${exact}`}
        </time>
    );
}
