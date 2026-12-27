import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { BellRing, MonitorSmartphone, Send } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { NotificationSettingsDto, PushDeviceDto } from "@/shared/api/schema";
import { formatDateTime } from "@/shared/i18n/format";
import { pageOf } from "@/shared/lib/pagedList";
import { browserPushQuery, pushApi, pushKeys, pushSettingsQuery } from "@/shared/push/pushApi";
import type { BrowserPush } from "@/shared/push/browserPush";
import { turnPushOff, turnPushOn } from "@/shared/push/pushDevice";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { Icon } from "@/shared/ui/Icon";
import { List, ListItem } from "@/shared/ui/List";
import { Pager } from "@/shared/ui/Pager";
import { toast } from "@/shared/ui/Toast";
import { ChannelCategories } from "./ChannelCategories";

/**
 * The notifications of the person's browsers: turning them on here, the browsers that have them and what they tell of.
 * Nothing is shown while the server does not send them and no browser has them.
 * @param props The settings as the server keeps them.
 * @returns The card.
 */
export function PushCard({ settings }: { readonly settings: NotificationSettingsDto }) {
    const { t } = useLingui();
    const push = useQuery({ ...pushSettingsQuery, meta: { loadErrors: "quiet" } });
    const browser = useQuery(browserPushQuery);
    const queryClient = useQueryClient();
    const [busy, setBusy] = useState<"on" | "test" | null>(null);
    const [page, setPage] = useState(1);

    const devices = push.data?.devices ?? [];
    const listed = pageOf(devices, page, 10);
    const publicKey = push.data?.publicKey;
    if (!settings.push.available && devices.length === 0) {
        return null;
    }

    const isOnHere = devices.some((device) => device.fingerprint === browser.data?.fingerprint);

    /**
     * Turns the notifications on in this browser.
     * @param key The cabinet's public key.
     */
    async function turnOn(key: string): Promise<void> {
        setBusy("on");
        try {
            if ((await turnPushOn(key)) === "granted") {
                toast(t`Сповіщення на цьому пристрої увімкнено`);
            }
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося увімкнути сповіщення. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setBusy(null);
            await queryClient.invalidateQueries({ queryKey: pushKeys.all });
        }
    }

    /**
     * Sends a notification to every browser of the person to try them.
     */
    async function test(): Promise<void> {
        setBusy("test");
        try {
            const { sent } = await pushApi.test();
            if (sent > 0) {
                toast(t`Пробне сповіщення надіслано. Якщо його не видно, дозвольте браузеру сповіщення в налаштуваннях системи.`);
            } else {
                toast(t`Пробне сповіщення не доставлено. Спробуйте пізніше.`, { tone: "error" });
            }
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося надіслати пробне сповіщення.`), { tone: "error" });
        } finally {
            setBusy(null);
            await queryClient.invalidateQueries({ queryKey: pushKeys.all });
        }
    }

    return (
        <Card
            title={t`Сповіщення в браузері`}
            subtitle={t`З'являються на екрані пристрою, навіть коли кабінет закрито. Містять назву документа чи звернення до підтримки, але не текст повідомлень.`}
        >
            <div className={layout.stackLg}>
                {push.isError && (
                    <p className={[layout.textSm, layout.muted].join(" ")}>
                        {describeError(push.error, t`Не вдалося завантажити список пристроїв.`)}
                    </p>
                )}
                {browser.data && !isOnHere && <Obstacle browser={browser.data} />}
                {devices.length > 0 && (
                    <List>
                        {listed.items.map((device) => (
                            <DeviceRow key={device.id} device={device} isHere={device.fingerprint === browser.data?.fingerprint} />
                        ))}
                    </List>
                )}
                <Pager page={listed.page} pageSize={listed.pageSize} totalCount={listed.totalCount} onPage={setPage} />
                <div className={layout.cluster}>
                    {publicKey && browser.data?.support === "supported" && browser.data.permission !== "denied" && !isOnHere && (
                        <Button variant="secondary" icon={BellRing} busy={busy === "on"} onClick={() => void turnOn(publicKey)}>
                            {t`Увімкнути на цьому пристрої`}
                        </Button>
                    )}
                    {publicKey && devices.length > 0 && (
                        <Button variant="ghost" icon={Send} busy={busy === "test"} onClick={() => void test()}>
                            {t`Надіслати пробне сповіщення`}
                        </Button>
                    )}
                </div>
                {devices.length > 0 && <ChannelCategories channel="push" settings={settings} />}
            </div>
        </Card>
    );
}

/**
 * Why the notifications cannot be turned on in this browser and what to do about it.
 * @param props What the browser says.
 * @returns The message, or nothing when they can.
 */
function Obstacle({ browser }: { readonly browser: BrowserPush }) {
    const { t } = useLingui();
    if (browser.support === "needs-install") {
        return (
            <Alert title={t`Додайте кабінет на початковий екран`}>
                {t`На iPhone та iPad сповіщення надходять лише від доданого сайту. Натисніть «Поділитися», потім «На початковий екран», відкрийте кабінет звідти й увімкніть сповіщення.`}
            </Alert>
        );
    }

    if (browser.support === "unsupported") {
        return <Alert>{t`Цей браузер не показує сповіщень. Відкрийте кабінет в іншому браузері або оновіть цей.`}</Alert>;
    }

    if (browser.permission === "denied") {
        return (
            <Alert title={t`Браузер блокує сповіщення кабінету`}>
                {t`Натисніть значок ліворуч від адреси сайту, відкрийте дозволи, дозвольте сповіщення й поверніться на цю сторінку.`}
            </Alert>
        );
    }

    return null;
}

/**
 * Props of {@link DeviceRow}.
 */
interface DeviceRowProps {
    /** The browser. */
    readonly device: PushDeviceDto;
    /** Whether it is the one this page is open in. */
    readonly isHere: boolean;
}

/**
 * A browser that has the notifications.
 * @param props The props.
 * @returns The row.
 */
function DeviceRow({ device, isHere }: DeviceRowProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [busy, setBusy] = useState(false);
    const name = device.browser || t`Невідомий браузер`;
    const added = formatDateTime(device.createdAt);
    const last = device.lastSuccessAt ? formatDateTime(device.lastSuccessAt) : null;

    /**
     * Turns the notifications off there.
     */
    async function turnOff(): Promise<void> {
        setBusy(true);
        try {
            await (isHere ? turnPushOff(device.id) : pushApi.remove(device.id));
            toast(t`Сповіщення на пристрої вимкнено`);
            // The pressed button goes with its row.
            document.querySelector<HTMLElement>("h1")?.focus({ preventScroll: true });
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося вимкнути сповіщення. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setBusy(false);
            await queryClient.invalidateQueries({ queryKey: pushKeys.all });
        }
    }

    return (
        <ListItem
            start={<Icon icon={MonitorSmartphone} />}
            title={
                <>
                    {name} {isHere && <Badge>{t`Цей пристрій`}</Badge>}
                </>
            }
            meta={last ? t`Увімкнено ${added} · Останнє сповіщення ${last}` : t`Увімкнено ${added}`}
            end={
                <Button
                    variant="secondary"
                    size="sm"
                    busy={busy}
                    aria-label={t`Вимкнути сповіщення: ${name}`}
                    onClick={() => void turnOff()}
                >
                    {t`Вимкнути`}
                </Button>
            }
        />
    );
}
