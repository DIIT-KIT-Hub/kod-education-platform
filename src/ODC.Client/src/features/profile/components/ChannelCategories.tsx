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
import { notificationSettingsQuery, profileApi } from "@/features/profile/api/profileApi";
import styles from "./ChannelCategories.module.css";

/**
 * What a channel tells of at once: a flag for every category.
 */
interface ChannelChoice {
    /** Documents waiting for the person. */
    readonly documentsAction: boolean;
    /** The progress of the person's own documents. */
    readonly documentsProgress: boolean;
    /** Chats. */
    readonly chats: boolean;
    /** Replies in the news. */
    readonly news: boolean;
    /** Requests to the support. */
    readonly requests: boolean;
}

/**
 * The categories in the order of the table of e-mails.
 */
const rows: readonly (readonly [keyof ChannelChoice, NotificationCategory])[] = [
    ["documentsAction", "DocumentsAction"],
    ["documentsProgress", "DocumentsProgress"],
    ["chats", "Chats"],
    ["news", "News"],
    ["requests", "Requests"],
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
 * What a channel tells of: a check box for every category, each saved as it is changed. There is no digest here, so
 * there is nothing else to choose.
 * @param props The props.
 * @returns The check boxes.
 */
export function ChannelCategories({ channel, settings }: ChannelCategoriesProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [draft, setDraft] = useState<ChannelChoice | null>(null);
    // One save after another: the last change is the one that stays.
    const saves = useRef(Promise.resolve());
    const { documentsAction, documentsProgress, chats, news, requests } = settings[channel];
    const choice: ChannelChoice = draft ?? { documentsAction, documentsProgress, chats, news, requests };

    /**
     * Saves the choice; the e-mails stay as they are saved.
     * @param next The choice.
     */
    async function save(next: ChannelChoice): Promise<void> {
        const change = channel === "push" ? { push: next } : { telegram: next };
        // Saves wait for one another: the e-mail's settings may have changed since the click.
        const latest = queryClient.getQueryData(notificationSettingsQuery.queryKey) ?? settings;
        try {
            await profileApi.notifications({
                emailEnabled: latest.emailEnabled,
                digestHour: latest.digestHour,
                documentsAction: latest.documentsAction,
                documentsProgress: latest.documentsProgress,
                chats: latest.chats,
                news: latest.news,
                requests: latest.requests,
                ...change,
            });
            // A read under way would bring the former settings back.
            await queryClient.cancelQueries({ queryKey: notificationSettingsQuery.queryKey });
            queryClient.setQueryData(
                notificationSettingsQuery.queryKey,
                (saved) => saved && { ...saved, [channel]: { ...saved[channel], ...next } },
            );
            setDraft((current) => (current === next ? null : current));
        } catch (failure) {
            setDraft(null);
            toast(describeError(failure, t`Не вдалося зберегти налаштування сповіщень.`), { tone: "error" });
        }
    }

    /**
     * Changes a category.
     * @param field The category.
     * @param isOn Whether the channel tells of it.
     */
    function change(field: keyof ChannelChoice, isOn: boolean): void {
        const next = { ...choice, [field]: isOn };
        setDraft(next);
        saves.current = saves.current.then(() => save(next));
    }

    return (
        <fieldset className={styles.group}>
            <legend className={styles.legend}>{t(legends[channel])}</legend>
            {rows.map(([field, category]) => (
                <Checkbox key={field} checked={choice[field]} onChange={(event) => change(field, event.target.checked)}>
                    {t(notificationCategoryNames[category])}
                </Checkbox>
            ))}
        </fieldset>
    );
}
