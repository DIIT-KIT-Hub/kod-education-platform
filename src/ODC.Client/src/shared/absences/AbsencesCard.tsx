import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { CalendarPlus, UserCheck } from "lucide-react";
import { useState } from "react";
import { isRefusal } from "@/shared/api/loadErrors";
import { describeError } from "@/shared/api/problem";
import type { AbsenceDto } from "@/shared/api/schema";
import { formatDay } from "@/shared/i18n/format";
import { pageOf } from "@/shared/lib/pagedList";
import layout from "@/shared/styles/layout.module.css";
import { Avatar } from "@/shared/ui/Avatar";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { EmptyState } from "@/shared/ui/EmptyState";
import { List, ListItem } from "@/shared/ui/List";
import { Pager } from "@/shared/ui/Pager";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { AbsenceDialog } from "./AbsenceDialog";
import { absencesApi, absencesQuery } from "./absencesApi";
import styles from "./AbsencesCard.module.css";

/**
 * Props of {@link AbsencesCard}.
 */
export interface AbsencesCardProps {
    /** Whose absences. */
    readonly memberId: string;
    /** Whether they are the person's own (the profile), not those of somebody an administrator manages. */
    readonly own: boolean;
}

/**
 * A day of the calendar as people read it.
 * @param day The day (`yyyy-MM-dd`).
 * @returns The text.
 */
function dayText(day: string): string {
    // Noon keeps the day the same in Kyiv.
    return formatDay(`${day}T12:00:00Z`);
}

/**
 * When a person is away and who acts on their documents meanwhile.
 * @param props The props.
 * @returns The card, or nothing when the absences are not the user's to see.
 */
export function AbsencesCard({ memberId, own }: AbsencesCardProps) {
    const { t } = useLingui();
    const absences = useQuery(absencesQuery(memberId));
    const [open, setOpen] = useState(false);
    // Every opening begins a fresh form.
    const [turn, setTurn] = useState(0);
    const [plannedPage, setPlannedPage] = useState(1);
    const [othersPage, setOthersPage] = useState(1);

    // A refresh that merely failed keeps the card with its open window.
    if (absences.isError && (!absences.data || isRefusal(absences.error))) {
        return null;
    }

    const planned = pageOf(absences.data?.absences ?? [], plannedPage, 10);
    const others = pageOf(absences.data?.standsInFor ?? [], othersPage, 10);
    return (
        <Card
            title={t`Відсутність і заступник`}
            subtitle={
                own
                    ? t`Поки Вас немає, заступник погоджує, підписує й ознайомлюється з документами замість Вас — від свого імені.`
                    : t`Поки людини немає, заступник погоджує, підписує й ознайомлюється з документами замість неї — від свого імені.`
            }
            actions={
                absences.data?.canRecord && (
                    <Button
                        variant="secondary"
                        icon={CalendarPlus}
                        onClick={() => {
                            setTurn(turn + 1);
                            setOpen(true);
                        }}
                    >
                        {t`Записати відсутність`}
                    </Button>
                )
            }
        >
            {absences.isPending && <SkeletonList rows={1} />}
            {absences.data && planned.totalCount === 0 && (
                <EmptyState
                    icon={UserCheck}
                    title={t`Відсутностей не записано`}
                    text={
                        absences.data.canRecord
                            ? t`Запишіть відпустку чи відрядження заздалегідь, щоб документи не зупинялися.`
                            : t`Ця людина має більше прав, ніж Ви, або працює й там, де Ви не керуєте користувачами. Відсутність вона записує сама у своєму профілі.`
                    }
                />
            )}
            {planned.totalCount > 0 && (
                <List>
                    {planned.items.map((absence) => (
                        <AbsenceRow key={absence.id} memberId={memberId} absence={absence} canEnd={absences.data?.canRecord === true} />
                    ))}
                </List>
            )}
            <Pager page={planned.page} pageSize={planned.pageSize} totalCount={planned.totalCount} onPage={setPlannedPage} />
            {others.totalCount > 0 && (
                <section className={styles.others}>
                    <h3 className={styles.title}>{own ? t`Ви заміщуєте` : t`Заміщує інших`}</h3>
                    <List>
                        {others.items.map(({ id, member, startsOn, endsOn, isCurrent }) => (
                            <ListItem
                                key={id}
                                start={<Avatar name={member.fullName} photoId={member.photoId} size="sm" decorative />}
                                title={member.fullName}
                                meta={`${dayText(startsOn)} — ${dayText(endsOn)}`}
                                end={isCurrent && <Badge tone="inverse">{t`Зараз`}</Badge>}
                            />
                        ))}
                    </List>
                    <Pager page={others.page} pageSize={others.pageSize} totalCount={others.totalCount} onPage={setOthersPage} />
                </section>
            )}
            {absences.data && <AbsenceDialog key={turn} memberId={memberId} own={own} open={open} onClose={() => setOpen(false)} />}
        </Card>
    );
}

/**
 * Props of {@link AbsenceRow}.
 */
interface AbsenceRowProps {
    /** The person. */
    readonly memberId: string;
    /** The absence. */
    readonly absence: AbsenceDto;
    /** Whether the current user may end it: only whoever could record it again. */
    readonly canEnd: boolean;
}

/**
 * An absence with its substitute and the button that ends it.
 * @param props The props.
 * @returns The row.
 */
function AbsenceRow({ memberId, absence, canEnd }: AbsenceRowProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [busy, setBusy] = useState(false);
    const { substitute, isCurrent, note } = absence;
    const from = dayText(absence.startsOn);
    const to = dayText(absence.endsOn);
    const name = substitute.fullName;

    /**
     * Ends an absence that lasts, or cancels a planned one, after a confirmation.
     */
    async function end(): Promise<void> {
        const confirmed = await confirm({
            title: isCurrent ? t`Завершити відсутність?` : t`Скасувати відсутність?`,
            text: t`${name} більше не зможе працювати з документами замість відсутньої людини. Уже виконане залишиться.`,
            confirmText: isCurrent ? t`Завершити відсутність` : t`Скасувати відсутність`,
            danger: true,
        });
        if (!confirmed) {
            return;
        }

        setBusy(true);
        try {
            await absencesApi.end(memberId, absence.id);
            toast(isCurrent ? t`Відсутність завершено` : t`Відсутність скасовано`);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося завершити відсутність. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setBusy(false);
            await queryClient.invalidateQueries({ queryKey: absencesQuery(memberId).queryKey });
        }
    }

    return (
        <ListItem
            start={<Avatar name={name} photoId={substitute.photoId} size="sm" decorative />}
            title={`${from} — ${to}`}
            meta={
                <span className={styles.about}>
                    <span>{t`Заступник: ${name}`}</span>
                    {note && <span>{note}</span>}
                </span>
            }
            end={
                <span className={layout.cluster}>
                    {isCurrent && <Badge tone="inverse">{t`Зараз`}</Badge>}
                    {canEnd && (
                        <Button
                            variant="secondary"
                            busy={busy}
                            aria-label={isCurrent ? t`Завершити відсутність ${from} — ${to}` : t`Скасувати відсутність ${from} — ${to}`}
                            onClick={() => void end()}
                        >
                            {isCurrent ? t`Завершити` : t`Скасувати`}
                        </Button>
                    )}
                </span>
            }
        />
    );
}
