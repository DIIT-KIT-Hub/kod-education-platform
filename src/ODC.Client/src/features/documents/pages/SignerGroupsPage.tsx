import { Plural, useLingui } from "@lingui/react/macro";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Pencil, Plus, Trash2, Users } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { SignerGroupDto } from "@/shared/api/schema";
import { pageOf } from "@/shared/lib/pagedList";
import { insideQuotes } from "@/shared/lib/quotes";
import { pageSizeOf, useViewParams } from "@/shared/lib/viewParams";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { confirm } from "@/shared/ui/ConfirmHost";
import { DataGrid, type GridColumn } from "@/shared/ui/DataGrid";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { refreshSignerGroups, signerGroupsApi, signerGroupsQuery } from "@/features/documents/api/signerGroupsApi";
import { SignerGroupDialog } from "@/features/documents/components/SignerGroupDialog";

/** How many names of a group a row shows. */
const shownNames = 3;

/**
 * What the dialog is open for: a new group, or one that is changed. The number begins a fresh form every time.
 */
interface Editing {
    /** The group; null for a new one. */
    readonly group: SignerGroupDto | null;
    /** Which opening it is. */
    readonly turn: number;
}

/**
 * The groups a step of a route may be addressed to, each with its people.
 * @returns The page.
 */
export function SignerGroupsPage() {
    const { t } = useLingui();
    const [params] = useViewParams();
    const groups = useQuery(signerGroupsQuery);
    const [open, setOpen] = useState(false);
    const [editing, setEditing] = useState<Editing>({ group: null, turn: 0 });

    /**
     * Opens the dialog.
     * @param group The group to change; null for a new one.
     */
    function edit(group: SignerGroupDto | null): void {
        setEditing({ group, turn: editing.turn + 1 });
        setOpen(true);
    }

    const columns: GridColumn<SignerGroupDto>[] = [
        { key: "name", title: t`Група`, primary: true, render: (group) => <span className={layout.strong}>{group.name}</span> },
        { key: "people", title: t`Учасники групи`, render: (group) => <GroupPeople group={group} /> },
        {
            key: "actions",
            title: t`Дії`,
            actions: true,
            render: (group) => <GroupTools group={group} onEdit={() => edit(group)} />,
        },
    ];
    const create = (
        <Button icon={Plus} onClick={() => edit(null)}>
            {t`Нова група`}
        </Button>
    );

    return (
        <>
            <PageHeader
                title={t`Групи для маршрутів`}
                subtitle={t`Етап маршруту можна адресувати групі: документ отримають усі її учасники, а діє будь-хто з них.`}
                breadcrumbs={[
                    { text: t`Документи`, to: "/documents" },
                    { text: t`Збережені маршрути`, to: "/documents/routes" },
                    { text: t`Групи` },
                ]}
                actions={groups.data && groups.data.length > 0 && create}
            />
            {groups.isPending && <SkeletonTable columns={3} />}
            {groups.data && (
                <DataGrid
                    columns={columns}
                    result={pageOf(groups.data, Number(params.get("page")), pageSizeOf(params, 20))}
                    rowKey={(group) => group.id}
                    caption={t`Групи для маршрутів`}
                    emptyIcon={Users}
                    emptyTitle={t`Груп ще немає`}
                    emptyText={t`Створіть групу з людей, які виконують те саме: наприклад, бухгалтерію або канцелярію.`}
                    emptyAction={create}
                />
            )}
            <SignerGroupDialog key={editing.turn} group={editing.group} open={open} onClose={() => setOpen(false)} />
        </>
    );
}

/**
 * The first people of a group and how many more there are.
 * @param props The group.
 * @returns The text.
 */
function GroupPeople({ group }: { readonly group: SignerGroupDto }) {
    const { members } = group;
    const rest = members.length - shownNames;
    return (
        <span>
            {members
                .slice(0, shownNames)
                .map((member) => member.fullName)
                .join(", ")}
            {rest > 0 && " "}
            {rest > 0 && <Plural value={rest} one="і ще # людина" few="і ще # людини" many="і ще # людей" other="і ще # людини" />}
        </span>
    );
}

/**
 * What can be done with a group.
 * @param props The group and what opens its form.
 * @returns The buttons.
 */
function GroupTools({ group, onEdit }: { readonly group: SignerGroupDto; readonly onEdit: () => void }) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const name = insideQuotes(group.name);
    const remove = useMutation({
        mutationFn: () => signerGroupsApi.remove(group.id),
        onSuccess: async () => {
            // The pressed button goes with its row.
            document.querySelector<HTMLElement>("h1")?.focus();
            await refreshSignerGroups(queryClient);
            toast(t`Групу видалено`);
        },
        onError: (failure) => toast(describeError(failure, t`Не вдалося видалити групу. Спробуйте ще раз.`), { tone: "error" }),
    });

    /**
     * Deletes the group after a question.
     */
    async function askToRemove(): Promise<void> {
        const confirmed = await confirm({
            title: t`Видалити групу?`,
            text: t`Групу «${name}» більше не можна буде обрати в маршруті.`,
            confirmText: t`Видалити групу`,
            danger: true,
        });
        if (confirmed) {
            remove.mutate();
        }
    }

    return (
        <span className={layout.row}>
            <Button variant="ghost" size="sm" iconOnly icon={Pencil} onClick={onEdit}>
                {t`Редагувати групу «${name}»`}
            </Button>
            <Button variant="ghost" size="sm" iconOnly icon={Trash2} busy={remove.isPending} onClick={() => void askToRemove()}>
                {t`Видалити групу «${name}»`}
            </Button>
        </span>
    );
}
