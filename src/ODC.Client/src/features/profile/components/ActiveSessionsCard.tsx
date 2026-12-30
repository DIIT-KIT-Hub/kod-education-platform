import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { MonitorSmartphone, ShieldCheck } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { ActiveSessionDto } from "@/shared/api/schema";
import { formatDateTime } from "@/shared/i18n/format";
import { pageOf } from "@/shared/lib/pagedList";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { Icon } from "@/shared/ui/Icon";
import { List, ListItem } from "@/shared/ui/List";
import { Pager } from "@/shared/ui/Pager";
import { toast } from "@/shared/ui/Toast";
import { profileApi, sessionsQuery } from "@/features/profile/api/profileApi";
import { describeDevice } from "@/features/profile/lib/device";
import { protectedUntil } from "@/features/profile/lib/freshSession";
import styles from "./ActiveSessionsCard.module.css";

/**
 * The person's active sessions (sign-ins that stand), the one active last first, with a button that ends each of the other ones.
 * @returns The card.
 */
export function ActiveSessionsCard() {
    const { t } = useLingui();
    const sessions = useQuery({ ...sessionsQuery, meta: { loadErrors: "quiet" } });
    const [page, setPage] = useState(1);
    const listed = pageOf(sessions.data ?? [], page, 10);
    const until = protectedUntil(sessions.data);
    const moment = until ? formatDateTime(until) : "";

    return (
        <Card
            className={styles.card}
            title={t`Активні сеанси`}
            subtitle={t`Браузери, у яких відкрито Ваш кабінет. Якщо не впізнаєте сеанс, завершіть його й змініть пароль.`}
        >
            {sessions.isError && (
                <p className={[layout.textSm, layout.muted].join(" ")}>
                    {describeError(sessions.error, t`Не вдалося завантажити активні сеанси.`)}
                </p>
            )}
            {until && (
                <Alert tone="outline" icon={ShieldCheck} title={t`Давніші сеанси захищено`}>
                    {t`Ви нещодавно вперше ввійшли в цьому браузері. Завершити звідси давніші сеанси можна буде після ${moment}. На давнішому пристрої це можна зробити вже зараз.`}
                </Alert>
            )}
            {listed.totalCount > 0 && (
                <List>
                    {listed.items.map((session) => (
                        <SessionRow key={session.id} session={session} />
                    ))}
                </List>
            )}
            <Pager page={listed.page} pageSize={listed.pageSize} totalCount={listed.totalCount} onPage={setPage} />
        </Card>
    );
}

/**
 * A session of the list.
 * @param props The session.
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
     * Ends the session after a confirmation (the server also asks for a fresh second factor: `fetchWithStepUp`).
     */
    async function end(): Promise<void> {
        const confirmed = await confirm({
            title: t`Завершити сеанс «${device}»?`,
            text: t`Щоб працювати в тому браузері далі, доведеться ввійти знову.`,
            confirmText: t`Завершити сеанс`,
            danger: true,
        });
        if (!confirmed) {
            return;
        }

        setBusy(true);
        try {
            await profileApi.endSession(session.id);
            toast(t({ message: "Сеанс завершено", context: "session" }));
            // The pressed button goes with its row.
            document.querySelector<HTMLElement>("h1")?.focus({ preventScroll: true });
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося завершити сеанс. Спробуйте ще раз.`), { tone: "error" });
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
                ) : session.canEnd ? (
                    <Button variant="secondary" busy={busy} aria-label={t`Завершити сеанс «${device}»`} onClick={() => void end()}>
                        {t`Завершити`}
                    </Button>
                ) : (
                    <Badge tone="outline">{t`Захищено`}</Badge>
                )
            }
        />
    );
}
