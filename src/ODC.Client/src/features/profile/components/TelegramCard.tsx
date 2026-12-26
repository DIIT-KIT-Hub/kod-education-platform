import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { ExternalLink, Send, Unlink } from "lucide-react";
import { useEffect, useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { NotificationSettingsDto, TelegramInvitationDto } from "@/shared/api/schema";
import { formatClock, formatDateTime } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { toast } from "@/shared/ui/Toast";
import { telegramApi, telegramQuery } from "@/features/profile/api/channelsApi";
import { ChannelCategories } from "./ChannelCategories";

/**
 * How often the page asks whether the bot was started, in milliseconds.
 */
const waitingInterval = 3000;

/**
 * The notifications in Telegram: connecting the person's chat with the bot, what it tells of and disconnecting. Nothing is
 * shown while the cabinet has no bot and no chat is connected.
 * @param props The settings as the server keeps them.
 * @returns The card.
 */
export function TelegramCard({ settings }: { readonly settings: NotificationSettingsDto }) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [invitation, setInvitation] = useState<TelegramInvitationDto | null>(null);
    const [busy, setBusy] = useState(false);
    const telegram = useQuery({
        ...telegramQuery,
        meta: { loadErrors: "quiet" },
        refetchInterval: (query) => (invitation && !query.state.data?.linkedAt ? waitingInterval : false),
    });

    // A link that is too old is taken away with the waiting.
    useEffect(() => {
        if (!invitation) {
            return;
        }

        const timer = window.setTimeout(() => setInvitation(null), Math.max(0, Date.parse(invitation.expiresAt) - Date.now()));
        return () => window.clearTimeout(timer);
    }, [invitation]);

    const linkedAt = telegram.data?.linkedAt;
    if (!settings.telegram.available && !linkedAt) {
        return null;
    }

    /**
     * Asks for the link that connects a chat.
     */
    async function invite(): Promise<void> {
        setBusy(true);
        try {
            setInvitation(await telegramApi.invite());
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося підготувати посилання. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setBusy(false);
        }
    }

    /**
     * Disconnects the chat after a confirmation.
     */
    async function disconnect(): Promise<void> {
        const confirmed = await confirm({
            title: t`Відключити Telegram?`,
            text: t`Бот більше не надсилатиме Вам сповіщень. Підключити його знову можна будь-коли.`,
            confirmText: t`Відключити`,
            danger: true,
        });
        if (!confirmed) {
            return;
        }

        setBusy(true);
        try {
            await telegramApi.disconnect();
            setInvitation(null);
            toast(t`Telegram відключено`);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося відключити Telegram. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setBusy(false);
            await queryClient.invalidateQueries({ queryKey: telegramQuery.queryKey });
        }
    }

    const since = linkedAt ? formatDateTime(linkedAt) : "";
    const until = invitation ? formatClock(invitation.expiresAt) : "";

    return (
        <Card
            title={t`Сповіщення в Telegram`}
            subtitle={t`Бот кабінету повідомить про подію й дасть посилання, щоб відкрити її в кабінеті.`}
        >
            <div className={layout.stackLg}>
                <p>
                    {t`Повідомлення бота може прочитати сам Telegram. Тому в них є лише вид події та посилання: без назв, номерів, імен і назви організації.`}
                </p>
                {telegram.isError && (
                    <p className={[layout.textSm, layout.muted].join(" ")}>
                        {describeError(telegram.error, t`Не вдалося дізнатися, чи підключено Telegram.`)}
                    </p>
                )}
                {linkedAt && <p role="status">{t`Telegram підключено ${since}.`}</p>}
                {!linkedAt && invitation && (
                    <Alert title={t`Відкрийте бота й натисніть «Почати»`} icon={Send}>
                        <div className={layout.stackSm}>
                            <p>{t`Посилання особисте, не передавайте його нікому. Воно діє до ${until}.`}</p>
                            <div>
                                <ButtonLink href={invitation.url} newTab variant="secondary" icon={ExternalLink}>
                                    {t`Відкрити Telegram`}
                                </ButtonLink>
                            </div>
                        </div>
                    </Alert>
                )}
                {linkedAt && <ChannelCategories channel="telegram" settings={settings} />}
                {telegram.data && (linkedAt || !invitation) && (
                    <div>
                        {linkedAt ? (
                            <Button variant="dangerQuiet" icon={Unlink} busy={busy} onClick={() => void disconnect()}>
                                {t`Відключити Telegram`}
                            </Button>
                        ) : (
                            <Button variant="secondary" icon={Send} busy={busy} onClick={() => void invite()}>
                                {t`Підключити Telegram`}
                            </Button>
                        )}
                    </div>
                )}
            </div>
        </Card>
    );
}
