import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { MonitorSmartphone } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { ActiveSessionDto } from "@/shared/api/schema";
import { formatDateTime } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { Icon } from "@/shared/ui/Icon";
import { List, ListItem } from "@/shared/ui/List";
import { toast } from "@/shared/ui/Toast";
import { profileApi, sessionsQuery } from "@/features/profile/api/profileApi";
import { describeDevice } from "@/features/profile/lib/device";
import styles from "./ActiveSessionsCard.module.css";

/**
 * The person's active sign-ins, the one active last first, with a button that ends each of the other ones.
 * @returns The card.
 */
export function ActiveSessionsCard() {
    const { t } = useLingui();
    const sessions = useQuery(sessionsQuery);

    return (
        <Card
            className={styles.card}
            title={t`Активні входи`}
            subtitle={t`Браузери, у яких відкрито Ваш кабінет. Якщо не впізнаєте вхід, завершіть його й змініть пароль.`}
        >
            {sessions.isError && (
                <p className={[layout.textSm, layout.muted].join(" ")}>
                    {describeError(sessions.error, t`Не вдалося завантажити активні входи.`)}
                </p>
            )}
            {sessions.data && sessions.data.length > 0 && (
                <List>
                    {sessions.data.map((session) => (
                        <SessionRow key={session.id} session={session} />
                    ))}
                </List>
            )}
        </Card>
    );
}

/**
 * A sign-in of the list.
 * @param props The sign-in.
 * @returns The row.
 */
function SessionRow({ session }: { readonly session: ActiveSessionDto }) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [busy, setBusy] = useState(false);
    const device = describeDevice(session.userAgent) ?? t`Невідомий браузер`;
    const started = formatDateTime(session.createdAt);
    const active = formatDateTime(session.lastActivityAt);
    const address = session.ipAddress;
    const facts = [
        address
            ? t`Вхід ${started} · Остання активність ${active} · IP-адреса ${address}`
            : t`Вхід ${started} · Остання активність ${active}`,
    ];
    if (session.isDeviceBound) {
        facts.push(t`Прив'язано до пристрою`);
    }

    /**
     * Ends the sign-in after a confirmation (the server also asks for a fresh second factor: `fetchWithStepUp`).
     */
    async function end(): Promise<void> {
        const confirmed = await confirm({
            title: t`Завершити вхід «${device}»?`,
            text: t`Щоб працювати в тому браузері далі, доведеться ввійти знову.`,
            confirmText: t`Завершити вхід`,
            danger: true,
        });
        if (!confirmed) {
            return;
        }

        setBusy(true);
        try {
            await profileApi.endSession(session.id);
            toast(t`Вхід завершено`);
            // The pressed button goes with its row.
            document.querySelector<HTMLElement>("h1")?.focus({ preventScroll: true });
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося завершити вхід. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setBusy(false);
            await queryClient.invalidateQueries({ queryKey: sessionsQuery.queryKey });
        }
    }

    return (
        <ListItem
            start={<Icon icon={MonitorSmartphone} />}
            title={device}
            meta={facts.join(" · ")}
            end={
                session.isCurrent ? (
                    <Badge>{t`Цей пристрій`}</Badge>
                ) : (
                    <Button variant="secondary" size="sm" busy={busy} aria-label={t`Завершити вхід «${device}»`} onClick={() => void end()}>
                        {t`Завершити`}
                    </Button>
                )
            }
        />
    );
}
