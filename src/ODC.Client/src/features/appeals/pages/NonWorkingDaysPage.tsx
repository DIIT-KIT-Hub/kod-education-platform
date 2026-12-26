import { useLingui } from "@lingui/react/macro";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { CalendarOff, Pencil, Plus, Trash2 } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { NonWorkingDayDto } from "@/shared/api/schema";
import { formatDay } from "@/shared/i18n/format";
import { pageOf } from "@/shared/lib/pagedList";
import { pageSizeOf, useViewParams } from "@/shared/lib/viewParams";
import { useAdminCrumbs } from "@/shared/session/useAdminCrumbs";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { confirm } from "@/shared/ui/ConfirmHost";
import { DataGrid, type GridColumn } from "@/shared/ui/DataGrid";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { nonWorkingDaysApi, nonWorkingDaysQuery } from "@/features/appeals/api/appealCatalogsApi";
import { refreshAppeals } from "@/features/appeals/api/appealsApi";
import { NonWorkingDayDialog } from "@/features/appeals/components/NonWorkingDayDialog";

/** What the dialog is open for. The number begins a fresh form every time. */
interface Editing {
    /** The day; null for a new one. */
    readonly day: NonWorkingDayDto | null;
    /** Which opening it is. */
    readonly turn: number;
}

/**
 * The days beside the weekends when the organization does not work: the terms counted in working days pass over them.
 * @returns The page.
 */
export function NonWorkingDaysPage() {
    const { t } = useLingui();
    const hub = useAdminCrumbs();
    const [params] = useViewParams();
    const days = useQuery(nonWorkingDaysQuery);
    const [open, setOpen] = useState(false);
    const [editing, setEditing] = useState<Editing>({ day: null, turn: 0 });

    /**
     * Opens the dialog.
     * @param day The day to change; null for a new one.
     */
    function edit(day: NonWorkingDayDto | null): void {
        setEditing({ day, turn: editing.turn + 1 });
        setOpen(true);
    }

    const columns: GridColumn<NonWorkingDayDto>[] = [
        { key: "day", title: t`День`, primary: true, render: (day) => <span className={layout.strong}>{formatDay(day.day)}</span> },
        { key: "name", title: t`Назва`, render: (day) => day.name },
        { key: "actions", title: t`Дії`, actions: true, render: (day) => <DayTools day={day} onEdit={() => edit(day)} /> },
    ];
    const create = (
        <Button icon={Plus} onClick={() => edit(null)}>
            {t`Додати день`}
        </Button>
    );

    return (
        <>
            <PageHeader
                title={t`Неробочі дні`}
                subtitle={t`Свята й перенесені вихідні. Їх не враховують у строках, які рахуються в робочих днях.`}
                breadcrumbs={[...hub, { text: t`Неробочі дні` }]}
                actions={days.data && days.data.length > 0 && create}
            />
            {days.isPending && <SkeletonTable columns={3} />}
            {days.data && (
                <DataGrid
                    columns={columns}
                    result={pageOf(days.data, Number(params.get("page")), pageSizeOf(params, 20))}
                    rowKey={(day) => day.id}
                    caption={t`Неробочі дні`}
                    emptyIcon={CalendarOff}
                    emptyTitle={t`Неробочих днів ще не додано`}
                    emptyText={t`Суботи й неділі вже вважаються неробочими. Додайте свята та інші неробочі дні організації.`}
                    emptyAction={create}
                />
            )}
            <NonWorkingDayDialog key={editing.turn} day={editing.day} open={open} onClose={() => setOpen(false)} />
        </>
    );
}

/**
 * What can be done with a day.
 * @param props The day and what opens its form.
 * @returns The buttons.
 */
function DayTools({ day, onEdit }: { readonly day: NonWorkingDayDto; readonly onEdit: () => void }) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const date = formatDay(day.day);
    const remove = useMutation({
        mutationFn: () => nonWorkingDaysApi.remove(day.id),
        onSuccess: async () => {
            // The pressed button goes with its row.
            document.querySelector<HTMLElement>("h1")?.focus();
            await refreshAppeals(queryClient);
            toast(t`Неробочий день видалено`);
        },
        onError: (failure) => toast(describeError(failure, t`Не вдалося видалити неробочий день. Спробуйте ще раз.`), { tone: "error" }),
    });

    /**
     * Deletes the day after a question.
     */
    async function askToRemove(): Promise<void> {
        const confirmed = await confirm({
            title: t`Видалити неробочий день?`,
            text: t`${date} знову вважатиметься робочим днем. Уже встановлені строки не зміняться.`,
            confirmText: t`Видалити неробочий день`,
            danger: true,
        });
        if (confirmed) {
            remove.mutate();
        }
    }

    return (
        <>
            <Button variant="ghost" size="sm" iconOnly icon={Pencil} onClick={onEdit}>
                {t`Редагувати день ${date}`}
            </Button>
            <Button variant="ghost" size="sm" iconOnly icon={Trash2} busy={remove.isPending} onClick={() => void askToRemove()}>
                {t`Видалити день ${date}`}
            </Button>
        </>
    );
}
