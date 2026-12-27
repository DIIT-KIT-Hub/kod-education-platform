import { useLingui } from "@lingui/react/macro";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { History, KeyRound, Pencil, Plus, Send, Trash2, Webhook } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { WebhookDto } from "@/shared/api/schema";
import { pageOf } from "@/shared/lib/pagedList";
import { insideQuotes } from "@/shared/lib/quotes";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Pager } from "@/shared/ui/Pager";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { integrationKeys, integrationsApi, webhooksQuery } from "@/features/integrations/api/integrationsApi";
import { disablingReasons, eventTitle } from "@/features/integrations/lib/display";
import { DeliveriesDialog } from "./DeliveriesDialog";
import { SecretDialog } from "./SecretDialog";
import { WebhookDialog } from "./WebhookDialog";
import styles from "./integrations.module.css";

/**
 * The webhooks of the organization: a card each, the form, the secret shown once and the log of deliveries.
 * @returns The tab.
 */
export function WebhooksTab() {
    const { t } = useLingui();
    const webhooks = useQuery(webhooksQuery);
    const [edited, setEdited] = useState<WebhookDto | "new" | null>(null);
    const [logged, setLogged] = useState<string | null>(null);
    const [secret, setSecret] = useState<string | null>(null);
    const [page, setPage] = useState(1);

    if (webhooks.isPending) {
        return <SkeletonList rows={3} framed />;
    }

    if (!webhooks.data) {
        // The reason is a toast (the query client).
        return null;
    }

    const listed = pageOf(webhooks.data, page, 10);
    const create = (
        <Button icon={Plus} onClick={() => setEdited("new")}>
            {t`Створити вебхук`}
        </Button>
    );

    return (
        <div className={layout.stack}>
            {webhooks.data.length === 0 ? (
                <Card>
                    <EmptyState
                        icon={Webhook}
                        title={t`Вебхуків ще немає`}
                        text={t`Додайте адресу іншої системи, і кабінет повідомлятиме її, коли документ надсилають, підписують або відхиляють.`}
                    >
                        {create}
                    </EmptyState>
                </Card>
            ) : (
                <>
                    <div className={styles.intro}>
                        <p
                            className={layout.muted}
                        >{t`Кабінет надсилає подію, щойно вона сталася. Назв і змісту документів у ній немає.`}</p>
                        {create}
                    </div>
                    <ul className={styles.webhooks}>
                        {listed.items.map((webhook) => (
                            <li key={webhook.id}>
                                <WebhookCard
                                    webhook={webhook}
                                    onEdit={() => setEdited(webhook)}
                                    onLog={() => setLogged(webhook.id)}
                                    onSecret={setSecret}
                                />
                            </li>
                        ))}
                    </ul>
                    <Pager page={listed.page} pageSize={listed.pageSize} totalCount={listed.totalCount} onPage={setPage} />
                </>
            )}
            <WebhookDialog
                webhook={edited}
                onClose={() => setEdited(null)}
                onCreated={(created) => {
                    setEdited(null);
                    setSecret(created);
                }}
            />
            <DeliveriesDialog webhook={webhooks.data.find((webhook) => webhook.id === logged) ?? null} onClose={() => setLogged(null)} />
            <SecretDialog
                secret={secret}
                title={t`Секрет вебхука`}
                text={t`Ним кабінет підписує кожну подію. Вкажіть його у своїй системі, щоб вона перевіряла підпис.`}
                onClose={() => setSecret(null)}
            />
        </div>
    );
}

/**
 * Props of {@link WebhookCard}.
 */
interface WebhookCardProps {
    /** The webhook. */
    readonly webhook: WebhookDto;
    /** Opens its form. */
    readonly onEdit: () => void;
    /** Opens its log. */
    readonly onLog: () => void;
    /** Shows its new secret. */
    readonly onSecret: (secret: string) => void;
}

/**
 * One webhook: where it sends, what about and what to do with it.
 * @param props The props.
 * @returns The card.
 */
function WebhookCard({ webhook, onEdit, onLog, onSecret }: WebhookCardProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const name = insideQuotes(webhook.name);
    const refresh = () => queryClient.invalidateQueries({ queryKey: integrationKeys.webhooks });
    const test = useMutation({
        mutationFn: () => integrationsApi.testWebhook(webhook.id),
        onSuccess: async () => {
            await refresh();
            toast(t`Перевірку надіслано`);
            onLog();
        },
        onError: (failure) => toast(describeError(failure, t`Не вдалося надіслати перевірку.`), { tone: "error" }),
    });
    const replace = useMutation({
        mutationFn: () => integrationsApi.replaceSecret(webhook.id),
        onSuccess: onSecret,
        onError: (failure) => toast(describeError(failure, t`Не вдалося змінити секрет. Спробуйте ще раз.`), { tone: "error" }),
    });
    const remove = useMutation({
        mutationFn: () => integrationsApi.removeWebhook(webhook.id),
        onSuccess: async () => {
            // The pressed button goes with its card.
            document.querySelector<HTMLElement>("h1")?.focus();
            await refresh();
            toast(t`Вебхук видалено`);
        },
        onError: (failure) => toast(describeError(failure, t`Не вдалося видалити вебхук. Спробуйте ще раз.`), { tone: "error" }),
    });

    /**
     * Asks and replaces the secret.
     */
    async function askToReplace(): Promise<void> {
        const confirmed = await confirm({
            title: t`Змінити секрет вебхука «${name}»?`,
            text: t`Старий секрет одразу перестане діяти. Поки Ви не вкажете новий у своїй системі, вона відхилятиме події.`,
            confirmText: t`Змінити секрет`,
            danger: true,
        });
        if (confirmed) {
            replace.mutate();
        }
    }

    /**
     * Asks and deletes the webhook.
     */
    async function askToRemove(): Promise<void> {
        const confirmed = await confirm({
            title: t`Видалити вебхук «${name}»?`,
            text: t`Кабінет більше не повідомлятиме цю адресу, а журнал доставки зникне.`,
            confirmText: t`Видалити вебхук`,
            danger: true,
        });
        if (confirmed) {
            remove.mutate();
        }
    }

    return (
        <Card>
            <div className={styles.webhook}>
                <div className={styles.lines}>
                    <div className={styles.head}>
                        <h2 className={styles.title}>{webhook.name}</h2>
                        {webhook.isActive ? (
                            webhook.consecutiveFailures > 0 ? (
                                <Badge tone="warning">{t`Невдалих спроб поспіль: ${webhook.consecutiveFailures}`}</Badge>
                            ) : (
                                <Badge tone="outline">{t`Увімкнено`}</Badge>
                            )
                        ) : (
                            <Badge tone={webhook.disabledReason ? "danger" : "neutral"}>{t`Вимкнено`}</Badge>
                        )}
                    </div>
                    <span className={styles.code}>{webhook.url}</span>
                </div>
                {webhook.disabledReason && <Alert tone="outline">{t(disablingReasons[webhook.disabledReason])}</Alert>}
                <ul className={styles.events} aria-label={t`Події`}>
                    {webhook.events.map((event) => {
                        const title = eventTitle(event);
                        return (
                            <li key={event}>
                                <Badge>{title ? t(title) : event}</Badge>
                            </li>
                        );
                    })}
                </ul>
                <div className={styles.tools}>
                    <Button
                        variant="secondary"
                        size="sm"
                        icon={Send}
                        disabled={!webhook.isActive}
                        busy={test.isPending}
                        onClick={() => test.mutate()}
                    >
                        {t({ message: "Перевірити", context: "webhook" })}
                    </Button>
                    <Button variant="ghost" size="sm" icon={History} onClick={onLog}>
                        {t`Журнал доставки`}
                    </Button>
                    <Button variant="ghost" size="sm" icon={Pencil} iconOnly onClick={onEdit}>
                        {t`Змінити вебхук «${name}»`}
                    </Button>
                    <Button variant="ghost" size="sm" icon={KeyRound} iconOnly busy={replace.isPending} onClick={() => void askToReplace()}>
                        {t`Змінити секрет вебхука «${name}»`}
                    </Button>
                    <Button variant="ghost" size="sm" icon={Trash2} iconOnly busy={remove.isPending} onClick={() => void askToRemove()}>
                        {t`Видалити вебхук «${name}»`}
                    </Button>
                </div>
            </div>
        </Card>
    );
}
