import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { useRef, useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { NotificationCategory, NotificationSettingsDto } from "@/shared/api/schema";
import { notificationCategoryNames } from "@/shared/i18n/display";
import { Checkbox } from "@/shared/ui/Checkbox";
import { toast } from "@/shared/ui/Toast";
import { saveNotificationSettings, type ChannelChoice } from "@/features/profile/api/profileApi";
import styles from "./ChannelCategories.module.css";

/**
 * A change of one category that is not saved yet. The object itself tells it from a later change of the same category.
 */
interface PendingChange {
    /** Whether the channel is to tell of the category. */
    readonly isOn: boolean;
}

/**
 * The categories in the order of the table of e-mails.
 */
const rows: readonly (readonly [keyof ChannelChoice, NotificationCategory])[] = [
    ["documentsAction", "DocumentsAction"],
    ["documentsProgress", "DocumentsProgress"],
    ["deals", "Deals"],
    ["chats", "Chats"],
    ["news", "News"],
    ["requests", "Requests"],
    ["exchange", "Exchange"],
];

/**
 * The name of the group in every channel.
 */
const legends: Record<"push" | "telegram", MessageDescriptor> = {
    push: msg`Про що сповіщати в браузері`,
    telegram: msg`Про що сповіщати в Telegram`,
};

/**
 * Props of {@link ChannelCategories}.
 */
export interface ChannelCategoriesProps {
    /** The channel. */
    readonly channel: "push" | "telegram";
    /** The settings as the server keeps them. */
    readonly settings: NotificationSettingsDto;
}

/**
 * Takes what a channel tells of out of its settings.
 * @param settings The settings of the channel.
 * @returns The choice.
 */
function choiceOf({ documentsAction, documentsProgress, deals, chats, news, requests, exchange }: ChannelChoice): ChannelChoice {
    return { documentsAction, documentsProgress, deals, chats, news, requests, exchange };
}

/**
 * What a channel tells of: a check box for every category, each saved as it is changed. There is no digest here, so
 * there is nothing else to choose. A change is of one category alone: when the settings changed elsewhere meanwhile, it is
 * saved on top of them and the person is told that the others are different now.
 * @param props The props.
 * @returns The check boxes.
 */
export function ChannelCategories({ channel, settings }: ChannelCategoriesProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [draft, setDraft] = useState<Partial<Record<keyof ChannelChoice, PendingChange>>>({});
    // One save after another: the last change is the one that stays.
    const saves = useRef(Promise.resolve());
    const saved = choiceOf(settings[channel]);

    /**
     * Saves a change of one category; everything else stays as it is saved.
     * @param field The category.
     * @param pending The change.
     */
    async function save(field: keyof ChannelChoice, pending: PendingChange): Promise<void> {
        const seen: ChannelChoice[] = [];
        try {
            await saveNotificationSettings(queryClient, settings, (current) => {
                const latest = choiceOf(current[channel]);
                seen.push(latest);
                const next = { ...latest, [field]: pending.isOn };
                return {
                    emailEnabled: current.emailEnabled,
                    digestHour: current.digestHour,
                    documentsAction: current.documentsAction,
                    documentsProgress: current.documentsProgress,
                    deals: current.deals,
                    chats: current.chats,
                    news: current.news,
                    requests: current.requests,
                    exchange: current.exchange,
                    ...(channel === "push" ? { push: next } : { telegram: next }),
                };
            });
            const [first, last] = [seen[0], seen.at(-1)];
            if (first && last && rows.some(([other]) => first[other] !== last[other])) {
                toast(
                    t`Ці налаштування щойно змінили в іншій вкладці або на іншому пристрої. Ваш вибір збережено, решту показано як є зараз.`,
                );
            }
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося зберегти налаштування сповіщень.`), { tone: "error" });
        }

        // Saved, it is in the settings; not saved, the box shows what is. A later change of the same category stays.
        setDraft((current) => (current[field] === pending ? { ...current, [field]: undefined } : current));
    }

    /**
     * Changes a category.
     * @param field The category.
     * @param isOn Whether the channel tells of it.
     */
    function change(field: keyof ChannelChoice, isOn: boolean): void {
        const pending: PendingChange = { isOn };
        setDraft((current) => ({ ...current, [field]: pending }));
        saves.current = saves.current.then(() => save(field, pending));
    }

    return (
        <fieldset className={styles.group}>
            <legend className={styles.legend}>{t(legends[channel])}</legend>
            {rows.map(([field, category]) => (
                <Checkbox
                    key={field}
                    checked={draft[field]?.isOn ?? saved[field]}
                    onChange={(event) => change(field, event.target.checked)}
                >
                    {t(notificationCategoryNames[category])}
                </Checkbox>
            ))}
        </fieldset>
    );
}
