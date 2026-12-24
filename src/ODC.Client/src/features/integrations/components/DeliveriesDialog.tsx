import { useLingui } from "@lingui/react/macro";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { History, RefreshCw, RotateCcw } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { WebhookDeliveryDto, WebhookDto } from "@/shared/api/schema";
import { formatDateTime } from "@/shared/i18n/format";
import { insideQuotes } from "@/shared/lib/quotes";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid, type GridColumn } from "@/shared/ui/DataGrid";
import { Dialog } from "@/shared/ui/Dialog";
import { Pager } from "@/shared/ui/Pager";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { deliveriesQuery, integrationKeys, integrationsApi } from "@/features/integrations/api/integrationsApi";
import { deliveryStates, eventTitle, failureOf } from "@/features/integrations/lib/display";
import styles from "./integrations.module.css";

/**
 * The log of what a webhook sent.
 * @param props The webhook (null while the dialog is closed) and what to call when it closes.
 * @returns The dialog.
 */
export function DeliveriesDialog({ webhook, onClose }: { readonly webhook: WebhookDto | null; readonly onClose: () => void }) {
    const { t } = useLingui();
    const name = insideQuotes(webhook?.name ?? "");
    return (
        <Dialog
            open={webhook !== null}
            onClose={onClose}
            wide
            title={t`Журнал доставки «${name}»`}
            description={t`Старі записи кабінет видаляє сам.`}
        >
            {webhook && <Deliveries key={webhook.id} webhook={webhook} />}
        </Dialog>
    );
}

/**
 * The deliveries of a webhook, a page at a time.
 * @param props The webhook.
 * @returns The table.
 */
function Deliveries({ webhook }: { readonly webhook: WebhookDto }) {
    const { t } = useLingui();
    const [page, setPage] = useState(1);
    const deliveries = useQuery(deliveriesQuery(webhook.id, page));
    if (deliveries.isPending) {
        return <SkeletonTable rows={4} columns={4} />;
    }

    if (!deliveries.data) {
        // The reason is a toast (the query client).
        return null;
    }

    const columns: GridColumn<WebhookDeliveryDto>[] = [
        { key: "event", title: t`Подія`, primary: true, render: (delivery) => <EventName name={delivery.eventType} /> },
        {
            key: "status",
            title: t`Статус`,
            render: (delivery) => <DeliveryState delivery={delivery} />,
        },
        { key: "attempts", title: t`Спроби`, numeric: true, end: true, render: (delivery) => delivery.attempts },
        {
            key: "code",
            title: t`Код відповіді`,
            numeric: true,
            end: true,
            render: (delivery) => delivery.lastStatusCode ?? "—",
        },
        { key: "time", title: t`Час`, numeric: true, render: (delivery) => formatDateTime(delivery.lastAttemptAt ?? delivery.createdAt) },
        {
            key: "actions",
            title: t`Дії`,
            actions: true,
            render: (delivery) =>
                webhook.isActive && delivery.status !== "Pending" ? <RetryButton webhookId={webhook.id} delivery={delivery} /> : null,
        },
    ];

    return (
        <div className={layout.stack}>
            <div className={layout.rowBetween}>
                <Pager
                    page={deliveries.data.page}
                    pageSize={deliveries.data.pageSize}
                    totalCount={deliveries.data.totalCount}
                    onPage={setPage}
                />
                <Button variant="ghost" size="sm" icon={RefreshCw} busy={deliveries.isFetching} onClick={() => void deliveries.refetch()}>
                    {t`Оновити`}
                </Button>
            </div>
            <DataGrid
                columns={columns}
                result={deliveries.data}
                rowKey={(delivery) => delivery.id}
                caption={t`Доставлені й недоставлені події`}
                emptyIcon={History}
                emptyTitle={t`Подій ще не було`}
                emptyText={t`Надішліть перевірку, щоб побачити, чи приймає її Ваш сервер.`}
                paged={false}
            />
        </div>
    );
}

/**
 * An event by its title and its public name.
 * @param props The public name.
 * @returns The two lines.
 */
function EventName({ name }: { readonly name: string }) {
    const { t } = useLingui();
    const title = eventTitle(name);
    return (
        <span className={styles.lines}>
            {title && <span className={styles.name}>{t(title)}</span>}
            <span className={styles.code}>{name}</span>
        </span>
    );
}

/**
 * Where a delivery stands: its state, why the last attempt failed and when the next one is due.
 * @param props The delivery.
 * @returns The lines.
 */
function DeliveryState({ delivery }: { readonly delivery: WebhookDeliveryDto }) {
    const { t } = useLingui();
    const state = deliveryStates[delivery.status];
    const failure = failureOf(delivery);
    const next = formatDateTime(delivery.nextAttemptAt);
    return (
        <span className={styles.lines}>
            <Badge tone={state.tone}>{t(state.title)}</Badge>
            {failure && <span className={layout.textSm}>{t(failure)}</span>}
            {delivery.status === "Pending" && delivery.attempts > 0 && delivery.nextAttemptAt && (
                <span className={[layout.textSm, layout.muted].join(" ")}>{t`Наступна спроба: ${next}`}</span>
            )}
        </span>
    );
}

/**
 * The button that sends an event again.
 * @param props The webhook and the delivery.
 * @returns The button.
 */
function RetryButton({ webhookId, delivery }: { readonly webhookId: string; readonly delivery: WebhookDeliveryDto }) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const retry = useMutation({
        mutationFn: () => integrationsApi.retryDelivery(webhookId, delivery.id),
        onSuccess: async () => {
            await queryClient.invalidateQueries({ queryKey: integrationKeys.webhooks });
            toast(t`Подію поставлено в чергу`);
        },
        onError: (failure) => toast(describeError(failure, t`Не вдалося надіслати подію ще раз.`), { tone: "error" }),
    });
    return (
        <Button variant="ghost" size="sm" icon={RotateCcw} iconOnly busy={retry.isPending} onClick={() => retry.mutate()}>
            {t`Надіслати ще раз`}
        </Button>
    );
}
