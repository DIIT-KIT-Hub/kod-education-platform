import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft, LifeBuoy, Lock, UserCheck } from "lucide-react";
import { useRef, useState } from "react";
import { useParams } from "react-router";
import { isGone, isRefusal } from "@/shared/api/loadErrors";
import { describeError } from "@/shared/api/problem";
import type { TicketCategory, TicketDetailsDto, TicketPriority, TicketStatus } from "@/shared/api/schema";
import { ticketCategoryNames, ticketPriorityNames, ticketStatusNames } from "@/shared/i18n/display";
import { formatDateTime } from "@/shared/i18n/format";
import { useCurrentUser } from "@/shared/session/session";
import { useAdminCrumbs } from "@/shared/session/useAdminCrumbs";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Field } from "@/shared/ui/Field";
import { PageHeader } from "@/shared/ui/PageHeader";
import { PersonName } from "@/shared/ui/PersonName";
import { Select } from "@/shared/ui/Select";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { handlersQuery, ticketApi, ticketKeys, ticketQuery } from "@/features/tickets/api/ticketsApi";
import { TicketStatusBadge } from "@/features/tickets/components/TicketStatusBadge";
import { ReplyBox, TicketThread } from "@/features/tickets/components/TicketThread";

/**
 * Gives a function that changes a request and loads the requests again; a refusal is a toast.
 * @returns The function: it takes the call that changes the request.
 */
function useTicketChange(): (change: () => Promise<unknown>) => Promise<void> {
    const { t } = useLingui();
    const queryClient = useQueryClient();

    return async (change) => {
        try {
            await change();
            await queryClient.invalidateQueries({ queryKey: ticketKeys.all });
        } catch (error) {
            toast(describeError(error, t`Не вдалося змінити звернення. Спробуйте ще раз.`), { tone: "error" });
        }
    };
}

/**
 * A request with its history: the author and the handlers write in it; a handler changes the state, the handler, the
 * category and the priority; the author may close it. Live notifications refresh it.
 * @returns The page.
 */
export function TicketPage() {
    const { t } = useLingui();
    const { id = "" } = useParams();
    const me = useCurrentUser().id;
    const hub = useAdminCrumbs();
    const run = useTicketChange();
    // The earlier parts of a long history the reader opened, and the request they belong to.
    const [opened, setOpened] = useState({ id, earlier: 0 });
    const earlier = opened.id === id ? opened.earlier : 0;
    const ticket = useQuery({ ...ticketQuery(id, earlier), meta: { loadErrors: "refusal-is-content" } });

    if (ticket.isPending) {
        return <SkeletonPage />;
    }

    if (ticket.data === undefined || isGone(ticket.error)) {
        // What does not exist or is out of reach is the page's own state; the reason of another failure is a toast, and a
        // reload that failed keeps the request already shown.
        return (
            <>
                <PageHeader title={t`Звернення до підтримки`} breadcrumbs={[{ text: t`Підтримка`, to: "/requests" }]} />
                {isRefusal(ticket.error) && (
                    <Card>
                        <EmptyState
                            icon={LifeBuoy}
                            title={t`Звернення не знайдено`}
                            text={t`Звернення не існує, або у Вас немає до нього доступу.`}
                        >
                            <ButtonLink to="/requests" icon={ArrowLeft}>
                                {t`До звернень`}
                            </ButtonLink>
                        </EmptyState>
                    </Card>
                )}
            </>
        );
    }

    const data = ticket.data;
    const fromAdmin = data.canManage && !data.isMine;
    return (
        <>
            <PageHeader
                title={data.subject}
                breadcrumbs={
                    fromAdmin
                        ? [...hub, { text: t`Звернення до підтримки`, to: "/admin/requests" }, { text: `№ ${data.number}` }]
                        : [{ text: t`Підтримка`, to: "/requests" }, { text: `№ ${data.number}` }]
                }
                actions={
                    data.canManage &&
                    data.assignee?.id !== me && (
                        <Button variant="secondary" icon={UserCheck} onClick={() => void run(() => ticketApi.assign(data.id, me))}>
                            {t`Взяти собі`}
                        </Button>
                    )
                }
            >
                <div className={layout.cluster}>
                    <TicketStatusBadge status={data.status} />
                    <span className={[layout.textSm, layout.muted].join(" ")}>
                        {t(ticketCategoryNames[data.category])} · {formatDateTime(data.createdAt)}
                    </span>
                </div>
            </PageHeader>

            <div className={layout.split}>
                <div className={layout.stackLg}>
                    <TicketThread
                        messages={data.messages}
                        description={data.description}
                        hasEarlier={data.hasEarlier}
                        loading={ticket.isFetching}
                        onLoadEarlier={() => setOpened({ id, earlier: earlier + 1 })}
                    />
                    {data.canReply ? (
                        <ReplyBox
                            // Of its own for every request: a reply begun in one must not go to the next.
                            key={data.id}
                            ticketId={data.id}
                            placeholder={data.isMine ? t`Додайте подробиці або дайте відповідь…` : t`Відповідь автору звернення…`}
                        />
                    ) : (
                        <Alert tone="outline" icon={Lock}>
                            {t`Звернення закрито: відповісти на нього не можна. Якщо питання залишилося, створіть нове звернення.`}
                        </Alert>
                    )}
                </div>
                <div className={layout.stackLg}>
                    {data.canManage && <ManageCard ticket={data} />}
                    <DetailsCard ticket={data} />
                    {!data.canManage && data.canClose && <CloseCard ticketId={data.id} />}
                </div>
            </div>
        </>
    );
}

/**
 * The facts of a request that the line under the title does not name: the category and the moment it was created are there.
 * @param props The request.
 * @returns The card.
 */
function DetailsCard({ ticket }: { readonly ticket: TicketDetailsDto }) {
    const { t } = useLingui();
    return (
        <Card title={t`Відомості`}>
            <DescriptionList
                items={[
                    [
                        t`Автор`,
                        <PersonName
                            name={ticket.author.fullName}
                            photoId={ticket.author.photoId}
                            meta={ticket.authorPosition ?? undefined}
                        />,
                    ],
                    ...(ticket.authorEmail
                        ? [[t`Електронна пошта`, <a href={`mailto:${ticket.authorEmail}`}>{ticket.authorEmail}</a>] as const]
                        : []),
                    // Whoever handles the request reads and changes these in «Опрацювання».
                    ...(ticket.canManage
                        ? []
                        : [
                              [
                                  t`Виконавець`,
                                  ticket.assignee ? (
                                      <PersonName name={ticket.assignee.fullName} photoId={ticket.assignee.photoId} />
                                  ) : (
                                      t`Не призначено`
                                  ),
                              ] as const,
                              [t`Пріоритет`, t(ticketPriorityNames[ticket.priority])] as const,
                          ]),
                    // Nothing happened yet: the moment is the one it was created at.
                    ...(ticket.lastActivityAt === ticket.createdAt
                        ? []
                        : [[t`Остання зміна`, formatDateTime(ticket.lastActivityAt)] as const]),
                ]}
            />
        </Card>
    );
}

/**
 * The controls of a handler: the state, the handler, the category and the priority.
 * @param props The request.
 * @returns The card.
 */
function ManageCard({ ticket }: { readonly ticket: TicketDetailsDto }) {
    const { t } = useLingui();
    const run = useTicketChange();
    const handlers = useQuery(handlersQuery);
    // The category and the priority go together: a change made while the former one is under way carries it along (null
    // while nothing is, and the request shown is current).
    const underWay = useRef<{ readonly category: TicketCategory; readonly priority: TicketPriority } | null>(null);

    /**
     * Changes the category or the priority.
     * @param change The new value.
     */
    async function classify(change: { readonly category: TicketCategory } | { readonly priority: TicketPriority }): Promise<void> {
        const next = { category: ticket.category, priority: ticket.priority, ...underWay.current, ...change };
        underWay.current = next;
        await run(() => ticketApi.classify(ticket.id, next.category, next.priority));
        if (underWay.current === next) {
            underWay.current = null;
        }
    }

    return (
        <Card title={t`Опрацювання`}>
            <div className={layout.stack}>
                <Field label={t`Статус`}>
                    {(ids) => (
                        <Select
                            {...ids}
                            value={ticket.status}
                            onChange={(value) => void run(() => ticketApi.changeStatus(ticket.id, value as TicketStatus))}
                            options={(Object.keys(ticketStatusNames) as TicketStatus[]).map((status) => ({
                                value: status,
                                label: t(ticketStatusNames[status]),
                            }))}
                        />
                    )}
                </Field>
                <Field label={t`Виконавець`}>
                    {(ids) => (
                        <Select
                            {...ids}
                            value={ticket.assignee?.id ?? ""}
                            onChange={(value) => void run(() => ticketApi.assign(ticket.id, value || null))}
                            options={[
                                { value: "", label: t`Не призначено` },
                                ...(handlers.data ?? []).map((handler) => ({ value: handler.id, label: handler.fullName })),
                            ]}
                        />
                    )}
                </Field>
                <Field label={t`Категорія`}>
                    {(ids) => (
                        <Select
                            {...ids}
                            value={ticket.category}
                            onChange={(value) => void classify({ category: value as TicketCategory })}
                            options={(Object.keys(ticketCategoryNames) as TicketCategory[]).map((category) => ({
                                value: category,
                                label: t(ticketCategoryNames[category]),
                            }))}
                        />
                    )}
                </Field>
                <Field label={t`Пріоритет`}>
                    {(ids) => (
                        <Select
                            {...ids}
                            value={ticket.priority}
                            onChange={(value) => void classify({ priority: value as TicketPriority })}
                            options={(Object.keys(ticketPriorityNames) as TicketPriority[]).map((priority) => ({
                                value: priority,
                                label: t(ticketPriorityNames[priority]),
                            }))}
                        />
                    )}
                </Field>
            </div>
        </Card>
    );
}

/**
 * Lets the author close (withdraw) their request.
 * @param props The request.
 * @returns The card.
 */
function CloseCard({ ticketId }: { readonly ticketId: string }) {
    const { t } = useLingui();
    const queryClient = useQueryClient();

    /**
     * Closes the request after a confirmation.
     */
    async function close(): Promise<void> {
        if (
            !(await confirm({
                title: t`Закрити звернення?`,
                text: t`Після закриття писати у зверненні не можна буде нікому.`,
                confirmText: t`Закрити`,
            }))
        ) {
            return;
        }

        try {
            await ticketApi.changeStatus(ticketId, "Closed");
            await queryClient.invalidateQueries({ queryKey: ticketKeys.all });
            toast(t`Звернення закрито`);
        } catch (error) {
            toast(describeError(error, t`Не вдалося змінити звернення. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    return (
        <Card>
            <div className={layout.stack}>
                <span className={[layout.textSm, layout.muted].join(" ")}>{t`Питання вирішилося або звернення більше не актуальне?`}</span>
                <Button variant="secondary" block icon={Lock} onClick={() => void close()}>
                    {t`Закрити звернення`}
                </Button>
            </div>
        </Card>
    );
}
