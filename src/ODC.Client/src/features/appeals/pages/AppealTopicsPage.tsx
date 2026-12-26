import { useLingui } from "@lingui/react/macro";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Pencil, Plus, Tags, Trash2 } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { AppealTopicDto } from "@/shared/api/schema";
import { pageOf } from "@/shared/lib/pagedList";
import { insideQuotes } from "@/shared/lib/quotes";
import { pageSizeOf, useViewParams } from "@/shared/lib/viewParams";
import { useAdminCrumbs } from "@/shared/session/useAdminCrumbs";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { confirm } from "@/shared/ui/ConfirmHost";
import { DataGrid, type GridColumn } from "@/shared/ui/DataGrid";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { appealTopicsApi, appealTopicsQuery } from "@/features/appeals/api/appealCatalogsApi";
import { refreshAppeals } from "@/features/appeals/api/appealsApi";
import { TopicDialog } from "@/features/appeals/components/TopicDialog";

/** What the dialog is open for. The number begins a fresh form every time. */
interface Editing {
    /** The topic; null for a new one. */
    readonly topic: AppealTopicDto | null;
    /** Which opening it is. */
    readonly turn: number;
}

/**
 * The topics citizens' appeals are sorted by.
 * @returns The page.
 */
export function AppealTopicsPage() {
    const { t } = useLingui();
    const hub = useAdminCrumbs();
    const [params] = useViewParams();
    const topics = useQuery(appealTopicsQuery);
    const [open, setOpen] = useState(false);
    const [editing, setEditing] = useState<Editing>({ topic: null, turn: 0 });

    /**
     * Opens the dialog.
     * @param topic The topic to change; null for a new one.
     */
    function edit(topic: AppealTopicDto | null): void {
        setEditing({ topic, turn: editing.turn + 1 });
        setOpen(true);
    }

    const columns: GridColumn<AppealTopicDto>[] = [
        {
            key: "name",
            title: t({ message: "Тема", context: "appeal" }),
            primary: true,
            render: (topic) => <span className={layout.strong}>{topic.name}</span>,
        },
        { key: "order", title: t`Порядок`, end: true, render: (topic) => topic.sortOrder },
        {
            key: "state",
            title: t`Статус`,
            render: (topic) => (topic.isActive ? <Badge>{t`Активна`}</Badge> : <Badge tone="dashed">{t`Неактивна`}</Badge>),
        },
        { key: "actions", title: t`Дії`, actions: true, render: (topic) => <TopicTools topic={topic} onEdit={() => edit(topic)} /> },
    ];
    const create = (
        <Button icon={Plus} onClick={() => edit(null)}>
            {t`Нова тема`}
        </Button>
    );

    return (
        <>
            <PageHeader
                title={t`Теми звернень`}
                subtitle={t`За ними групують звернення громадян у реєстрі та звіті.`}
                breadcrumbs={[...hub, { text: t`Теми звернень` }]}
                actions={topics.data && topics.data.length > 0 && create}
            />
            {topics.isPending && <SkeletonTable columns={4} />}
            {topics.data && (
                <DataGrid
                    columns={columns}
                    result={pageOf(topics.data, Number(params.get("page")), pageSizeOf(params, 20))}
                    rowKey={(topic) => topic.id}
                    caption={t`Теми звернень`}
                    emptyIcon={Tags}
                    emptyTitle={t`Тем ще немає`}
                    emptyText={t`Додайте теми, з якими до організації звертаються найчастіше.`}
                    emptyAction={create}
                />
            )}
            <TopicDialog key={editing.turn} topic={editing.topic} open={open} onClose={() => setOpen(false)} />
        </>
    );
}

/**
 * What can be done with a topic.
 * @param props The topic and what opens its form.
 * @returns The buttons.
 */
function TopicTools({ topic, onEdit }: { readonly topic: AppealTopicDto; readonly onEdit: () => void }) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const name = insideQuotes(topic.name);
    const remove = useMutation({
        mutationFn: () => appealTopicsApi.remove(topic.id),
        onSuccess: async () => {
            // The pressed button goes with its row.
            document.querySelector<HTMLElement>("h1")?.focus();
            await refreshAppeals(queryClient);
            toast(t`Тему видалено`);
        },
        onError: (failure) => toast(describeError(failure, t`Не вдалося видалити тему. Спробуйте ще раз.`), { tone: "error" }),
    });

    /**
     * Deletes the topic after a question.
     */
    async function askToRemove(): Promise<void> {
        const confirmed = await confirm({
            title: t`Видалити тему?`,
            text: t`Тему «${name}» буде видалено. Якщо її вже має якесь звернення, кабінет її не видалить: зробіть її неактивною.`,
            confirmText: t`Видалити тему`,
            danger: true,
        });
        if (confirmed) {
            remove.mutate();
        }
    }

    return (
        <>
            <Button variant="ghost" size="sm" iconOnly icon={Pencil} onClick={onEdit}>
                {t`Редагувати тему «${name}»`}
            </Button>
            <Button variant="ghost" size="sm" iconOnly icon={Trash2} busy={remove.isPending} onClick={() => void askToRemove()}>
                {t`Видалити тему «${name}»`}
            </Button>
        </>
    );
}
