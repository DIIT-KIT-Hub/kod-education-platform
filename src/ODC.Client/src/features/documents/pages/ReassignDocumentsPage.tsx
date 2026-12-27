import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { FileCheck2, UserCog } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { ReassignableDocumentDto, ReassignmentObstacle, ReassignmentResultDto, UserLookupItemDto } from "@/shared/api/schema";
import { numberName, participantRoleNames } from "@/shared/i18n/display";
import { readGridView } from "@/shared/lib/gridView";
import { useViewParams } from "@/shared/lib/viewParams";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { DeadlineBadge } from "@/shared/ui/DeadlineBadge";
import { PageHeader } from "@/shared/ui/PageHeader";
import { PersonSearch } from "@/shared/ui/PersonSearch";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import {
    maxReassigned,
    reassignDocuments,
    reassignmentPeopleQuery,
    reassignmentPreviewQuery,
    refreshReassignment,
} from "@/features/documents/api/reassignmentApi";
import styles from "./ReassignDocumentsPage.module.css";

/** Why a person cannot take the place of another one on a document. */
const obstacles: Record<ReassignmentObstacle, MessageDescriptor> = {
    OnRoute: msg`Уже є в маршруті`,
    NoPermission: msg`Бракує прав на цю дію`,
    BeingSigned: msg`Документ зараз підписують`,
    PartlySigned: msg`Частину документа вже підписано`,
};

/**
 * Puts one person in the place of another on all the documents that wait for them: who left, who is replaced for good. The
 * documents are shown first, then changed by one command.
 * @returns The page.
 */
export function ReassignDocumentsPage() {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [params, setParams] = useViewParams();
    const [from, setFrom] = useState<UserLookupItemDto | null>(null);
    const [to, setTo] = useState<UserLookupItemDto | null>(null);
    const [fromTerm, setFromTerm] = useState("");
    const [toTerm, setToTerm] = useState("");
    const [result, setResult] = useState<ReassignmentResultDto | null>(null);
    const awaited = useQuery(reassignmentPeopleQuery(fromTerm, true));
    const candidates = useQuery(reassignmentPeopleQuery(toTerm, false));
    const preview = useQuery(reassignmentPreviewQuery(from?.id ?? "", to?.id ?? "", readGridView(params)));
    const count = preview.data?.totalCount ?? 0;

    /**
     * Looks at the documents of another pair from the first page.
     */
    function begin(): void {
        setResult(null);
        const next = new URLSearchParams(params);
        next.delete("page");
        setParams(next, { replace: true });
    }

    const reassign = useMutation({
        mutationFn: (pair: { readonly fromId: string; readonly toId: string }) => reassignDocuments(pair.fromId, pair.toId),
        onSuccess: async (outcome) => {
            begin();
            setResult(outcome);
            await refreshReassignment(queryClient);
        },
        onError: (failure) => toast(describeError(failure, t`Не вдалося замінити учасника. Спробуйте ще раз.`), { tone: "error" }),
    });

    /**
     * Replaces the person after a question that names both and the number of the documents.
     */
    async function ask(): Promise<void> {
        if (!from || !to) {
            return;
        }

        const [absent, successor] = [from.fullName, to.fullName];
        const confirmed = await confirm({
            title: t`Замінити учасника в документах?`,
            text: t`Документів: ${count}. Замість: ${absent}. Діятиме: ${successor}. Етапи, ролі та строки не зміняться.`,
            confirmText: t`Замінити учасника`,
        });
        if (confirmed) {
            reassign.mutate({ fromId: from.id, toId: to.id });
        }
    }

    const columns: GridColumn<ReassignableDocumentDto>[] = [
        {
            key: "document",
            title: t`Документ`,
            sortKey: "document",
            primary: true,
            render: (document) => (
                <GridPrimary to={`/documents/${document.id}`} secondary={numberName(document.registrationNumber, t)}>
                    {document.title}
                </GridPrimary>
            ),
        },
        { key: "role", title: t`Роль`, sortKey: "role", render: ({ role }) => t(participantRoleNames[role]) },
        { key: "due", title: t`Строк`, sortKey: "due", render: ({ dueAt }) => (dueAt ? <DeadlineBadge dueAt={dueAt} /> : "—") },
        {
            key: "obstacle",
            title: t`Заміна`,
            sortKey: "obstacle",
            render: ({ obstacle }) =>
                obstacle ? <Badge tone="dashed">{t(obstacles[obstacle])}</Badge> : <Badge tone="outline">{t`Можлива`}</Badge>,
        },
    ];

    return (
        <>
            <PageHeader
                title={t`Заміна учасника`}
                subtitle={t`Передайте документи, які чекають на одну людину, іншій: наприклад, коли працівник звільнився.`}
                breadcrumbs={[
                    { text: t`Документи`, to: "/documents" },
                    { text: t`Огляд`, to: "/documents/overview" },
                    { text: t`Заміна учасника` },
                ]}
            />
            <div className={layout.stackLg}>
                <Card title={t`Кого й ким замінити`}>
                    <div className={styles.pair}>
                        <PersonSearch
                            label={t`Кого замінити`}
                            hint={t`Люди, на яких чекають документи, якими Ви керуєте.`}
                            term={fromTerm}
                            onTerm={setFromTerm}
                            found={awaited.data}
                            person={from}
                            onPerson={(person) => {
                                setFrom(person);
                                begin();
                            }}
                        />
                        <PersonSearch
                            label={t`Хто діятиме`}
                            hint={t`Працівник Вашої організації.`}
                            term={toTerm}
                            onTerm={setToTerm}
                            found={candidates.data?.filter((person) => person.id !== from?.id)}
                            person={to}
                            onPerson={(person) => {
                                setTo(person);
                                begin();
                            }}
                        />
                    </div>
                </Card>
                {result && <Outcome result={result} />}
                {from && to && from.id === to.id && <Alert>{t`Оберіть двох різних людей.`}</Alert>}
                {from && to && from.id !== to.id && (
                    <Card
                        title={t`Документи, які чекають`}
                        subtitle={t`За один раз буде змінено щонайбільше ${maxReassigned} документів. Ті, де заміна неможлива, залишаться без змін.`}
                        actions={
                            count > 0 && (
                                <Button icon={UserCog} busy={reassign.isPending} onClick={() => void ask()}>
                                    {t`Замінити в документах (${count})`}
                                </Button>
                            )
                        }
                    >
                        {preview.isPending && <SkeletonTable rows={4} columns={4} />}
                        {preview.data && (
                            <DataGrid
                                columns={columns}
                                result={preview.data}
                                rowKey={(document) => document.id}
                                caption={t`Документи, які чекають`}
                                emptyIcon={FileCheck2}
                                emptyTitle={t`На цю людину не чекає жоден документ`}
                                emptyText={t`Замінювати нічого: документи, якими Ви керуєте, на неї не чекають.`}
                            />
                        )}
                    </Card>
                )}
            </div>
        </>
    );
}

/**
 * What a replacement did, with what is left.
 * @param props The numbers.
 * @returns The message.
 */
function Outcome({ result }: { readonly result: ReassignmentResultDto }) {
    const { t } = useLingui();
    const { replaced, skipped, remaining } = result;
    return (
        <Alert tone="outline" icon={FileCheck2} title={t`Замінено в документах: ${replaced}`}>
            {skipped > 0 && <p>{t`Залишено без змін: ${skipped}. Причину вказано біля кожного документа.`}</p>}
            {remaining > 0 && <p>{t`Ще чекають на заміну: ${remaining}. Повторіть заміну, щоб змінити й їх.`}</p>}
        </Alert>
    );
}
