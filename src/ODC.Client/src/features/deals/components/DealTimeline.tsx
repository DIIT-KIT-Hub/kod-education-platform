import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { History } from "lucide-react";
import { useState } from "react";
import { Link } from "react-router";
import type { DealRoomDto, DealRoomTimelineItemDto } from "@/shared/api/schema";
import { ExportButton } from "@/shared/exchange/ExportButton";
import { formatDateTime } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Card } from "@/shared/ui/Card";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Icon } from "@/shared/ui/Icon";
import { Pager } from "@/shared/ui/Pager";
import { PersonName } from "@/shared/ui/PersonName";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { Timeline, TimelineItem } from "@/shared/ui/Timeline";
import { dealTimelineQuery, orderDealTimeline } from "@/features/deals/api/dealsApi";
import { lookOfEvent } from "@/features/deals/lib/timeline";

/**
 * What happened in a deal and to the documents of it the person sees, the newest first, with its export. A guest exports
 * nothing.
 * @param props The deal.
 * @returns The card.
 */
export function DealTimeline({ deal }: { readonly deal: DealRoomDto }) {
    const { t } = useLingui();
    const [page, setPage] = useState(1);
    const timeline = useQuery(dealTimelineQuery(deal.id, page));
    const events = timeline.data?.events;
    // Whoever is in the deal since it was created has missed nothing: only a later arrival is told where the list begins.
    const joined = timeline.data?.since;
    const since = joined && Date.parse(joined) > Date.parse(deal.createdAt) ? joined : null;
    const isLastPage = events !== undefined && events.page * events.pageSize >= events.totalCount;

    return (
        <Card
            title={t`Хронологія`}
            subtitle={
                since
                    ? t`Події, відколи Вас додано до угоди: ${formatDateTime(since)}. Спочатку найновіше.`
                    : t`Що й коли відбувалося в угоді. Спочатку найновіше.`
            }
            actions={
                !deal.isGuest && (
                    <ExportButton disabled={!events || events.totalCount === 0} run={(format) => orderDealTimeline(deal.id, format)} />
                )
            }
        >
            {timeline.isPending && <SkeletonList rows={5} media="icon" />}
            {events?.items.length === 0 && (
                <EmptyState icon={History} title={t`Подій ще немає`} text={t`Тут з'явиться все, що відбуватиметься в угоді.`} />
            )}
            {events && events.items.length > 0 && (
                <div className={layout.stack}>
                    <Timeline>
                        {events.items.map((item, index) => (
                            <EventItem key={`${item.moment}-${item.kind ?? item.documentEvent}-${item.documentId ?? index}`} item={item} />
                        ))}
                    </Timeline>
                    <Pager page={events.page} pageSize={events.pageSize} totalCount={events.totalCount} onPage={setPage} />
                    {timeline.data?.isTruncated && isLastPage && (
                        <p className={[layout.textSm, layout.muted].join(" ")}>
                            {deal.isGuest
                                ? t`Найраніші події не показано: їх забагато.`
                                : t`Найраніші події не показано: їх забагато. Усі вони є в експортованому файлі.`}
                        </p>
                    )}
                </div>
            )}
        </Card>
    );
}

/**
 * A line of the timeline.
 * @param props The line.
 * @returns The step.
 */
function EventItem({ item }: { readonly item: DealRoomTimelineItemDto }) {
    const { t } = useLingui();
    const { title, icon, isRefusal } = lookOfEvent(item);
    const { actor, person, onBehalfOf, fileName, documentId } = item;
    const document = [item.registrationNumber && `№ ${item.registrationNumber}`, item.title].filter(Boolean).join(" · ");

    return (
        <TimelineItem state={isRefusal ? "failed" : "done"} marker={<Icon icon={icon} size="sm" />}>
            <div className={layout.stackSm}>
                <span className={layout.strong}>{t(title)}</span>
                {person && person.id !== actor?.id && <span className={layout.textSm}>{person.fullName}</span>}
                {fileName && <span className={layout.textSm}>{fileName}</span>}
                {document &&
                    (documentId ? (
                        <Link className={[layout.link, layout.textSm].join(" ")} to={`/documents/${documentId}`}>
                            {document}
                        </Link>
                    ) : (
                        <span className={layout.textSm}>{document}</span>
                    ))}
                {actor && <PersonName name={actor.fullName} photoId={actor.photoId} meta={onBehalfOf && t`Замість: ${onBehalfOf}`} />}
                <time dateTime={item.moment} className={[layout.textXs, layout.muted].join(" ")}>
                    {formatDateTime(item.moment)}
                </time>
            </div>
        </TimelineItem>
    );
}
