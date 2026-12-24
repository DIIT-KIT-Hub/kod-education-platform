import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { MailCheck, Save } from "lucide-react";
import { useId, useState, type SyntheticEvent } from "react";
import { describeError } from "@/shared/api/problem";
import type { DeliveryMode, NotificationCategory, NotificationSettingsDto } from "@/shared/api/schema";
import { notificationCategoryNames } from "@/shared/i18n/display";
import { useUnsavedChanges } from "@/shared/lib/unsavedChanges";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { Checkbox } from "@/shared/ui/Checkbox";
import { Field } from "@/shared/ui/Field";
import { Select } from "@/shared/ui/Select";
import { toast } from "@/shared/ui/Toast";
import { notificationSettingsQuery, profileApi } from "@/features/profile/api/profileApi";
import styles from "./NotificationSettingsCard.module.css";

/**
 * What the person chooses about the e-mails: the settings without what the server says about the address and without the
 * other channels, which cards of their own change.
 */
type Choice = Omit<NotificationSettingsDto, "emailConfirmed" | "emailAvailable" | "push" | "telegram">;

/**
 * A row of the table: a category, the field of the settings that keeps its choice and what belongs to it.
 */
interface CategoryRow {
    /** The category. */
    readonly category: NotificationCategory;
    /** The field. */
    readonly field: "documentsAction" | "documentsProgress" | "chats" | "news" | "requests";
    /** What belongs to the category. */
    readonly hint: MessageDescriptor;
}

/**
 * The rows of the table in their order.
 */
const rows: readonly CategoryRow[] = [
    { category: "DocumentsAction", field: "documentsAction", hint: msg`Настала Ваша черга підписати` },
    { category: "DocumentsProgress", field: "documentsProgress", hint: msg`Ваш документ підписали або відхилили` },
    { category: "Chats", field: "chats", hint: msg`Нові повідомлення, без їхнього тексту` },
    { category: "News", field: "news", hint: msg`Відповіді на Ваші коментарі` },
    { category: "Requests", field: "requests", hint: msg`Відповіді, статус, призначення виконавця` },
];

/**
 * The columns of the table.
 */
const modes: readonly (readonly [DeliveryMode, MessageDescriptor])[] = [
    ["Off", msg`Не надсилати`],
    ["Immediately", msg`Одразу`],
    ["Digest", msg`У зведенні`],
];

/**
 * The hours of a day.
 */
const hours = Array.from({ length: 24 }, (_, hour) => ({ value: String(hour), label: `${String(hour).padStart(2, "0")}:00` }));

/**
 * Takes the person's choice out of the settings.
 * @param settings The settings.
 * @returns The choice.
 */
function choiceOf({
    emailEnabled,
    digestHour,
    documentsAction,
    documentsProgress,
    chats,
    news,
    requests,
}: NotificationSettingsDto): Choice {
    return { emailEnabled, digestHour, documentsAction, documentsProgress, chats, news, requests };
}

/**
 * Whether two choices are the same.
 * @param one A choice.
 * @param other Another choice.
 * @returns True when nothing differs.
 */
function isSame(one: Choice, other: Choice): boolean {
    return (
        one.emailEnabled === other.emailEnabled &&
        one.digestHour === other.digestHour &&
        rows.every(({ field }) => one[field] === other[field])
    );
}

/**
 * The e-mails about notifications: the main switch, a choice for every category and the hour of the digest. A choice made
 * while the switch is off, the address is not proven or the server sends no e-mails is kept for later.
 * @param props The settings as the server keeps them.
 * @returns The card.
 */
export function NotificationSettingsCard({ settings }: { readonly settings: NotificationSettingsDto }) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const group = useId();
    const [draft, setDraft] = useState<Choice | null>(null);
    const [busy, setBusy] = useState(false);

    const saved = choiceOf(settings);
    const choice = draft ?? saved;
    const isChanged = draft !== null && !isSame(draft, saved);
    const isBlocked = busy || !choice.emailEnabled;
    useUnsavedChanges(() => isChanged);

    /**
     * Saves the choice.
     * @param event The submit event.
     */
    async function save(event: SyntheticEvent): Promise<void> {
        event.preventDefault();
        if (busy || !isChanged) {
            return;
        }

        setBusy(true);
        try {
            await profileApi.notifications(choice);
            // A read under way would bring the former settings back.
            await queryClient.cancelQueries({ queryKey: notificationSettingsQuery.queryKey });
            // The other channels may have been changed meanwhile.
            queryClient.setQueryData(notificationSettingsQuery.queryKey, (current) => ({ ...settings, ...current, ...choice }));
            setDraft(null);
            toast(t`Налаштування сповіщень збережено`);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося зберегти налаштування сповіщень.`), { tone: "error" });
        } finally {
            setBusy(false);
        }
    }

    return (
        <div className={layout.stackLg}>
            {!settings.emailAvailable && (
                <Alert title={t`Кабінет зараз не надсилає листів`}>
                    <p>{t`Надсилання листів на сервері не налаштовано. Ваш вибір збережеться й почне діяти, щойно його увімкнуть.`}</p>
                </Alert>
            )}
            {settings.emailAvailable && !settings.emailConfirmed && (
                <Alert title={t`Підтвердьте електронну пошту`} icon={MailCheck}>
                    <div className={layout.stackSm}>
                        <p>{t`Листи про сповіщення надходять лише на підтверджену адресу. Отримайте код підтвердження в профілі.`}</p>
                        <div>
                            <ButtonLink to="/profile" variant="secondary">
                                {t`Перейти до профілю`}
                            </ButtonLink>
                        </div>
                    </div>
                </Alert>
            )}
            <Card title={t`Листи про сповіщення`} subtitle={t`Усі сповіщення й далі з'являтимуться в кабінеті, хоч би що Ви обрали тут.`}>
                <form className={layout.stackLg} noValidate onSubmit={(event) => void save(event)}>
                    <Checkbox
                        checked={choice.emailEnabled}
                        disabled={busy}
                        hint={t`Вимкніть, щоб не отримувати жодного листа про сповіщення.`}
                        onChange={(event) => setDraft({ ...choice, emailEnabled: event.target.checked })}
                    >
                        {t`Надсилати листи про сповіщення`}
                    </Checkbox>
                    <table className={styles.table}>
                        <caption className={layout.visuallyHidden}>{t`Коли надсилати листи про кожен вид сповіщень`}</caption>
                        <thead>
                            <tr>
                                <th scope="col">{t`Вид сповіщень`}</th>
                                {modes.map(([mode, name]) => (
                                    <th key={mode} scope="col">
                                        {t(name)}
                                    </th>
                                ))}
                            </tr>
                        </thead>
                        <tbody>
                            {rows.map(({ category, field, hint }) => {
                                const title = t(notificationCategoryNames[category]);
                                return (
                                    <tr key={category}>
                                        <th scope="row">
                                            {title}
                                            <small>{t(hint)}</small>
                                        </th>
                                        {modes.map(([mode, name]) => (
                                            <td key={mode}>
                                                <Checkbox
                                                    radio
                                                    className={styles.choice}
                                                    name={`${group}-${category}`}
                                                    value={mode}
                                                    checked={choice[field] === mode}
                                                    disabled={isBlocked}
                                                    onChange={() => setDraft({ ...choice, [field]: mode })}
                                                >
                                                    <span className={layout.visuallyHidden}>{`${title}: ${t(name)}`}</span>
                                                </Checkbox>
                                            </td>
                                        ))}
                                    </tr>
                                );
                            })}
                        </tbody>
                    </table>
                    <Field
                        className={styles.hour}
                        label={t`Година зведення`}
                        hint={t`За київським часом. Зведення — один лист на день із непрочитаними сповіщеннями; якщо нових немає, лист не надходить.`}
                    >
                        {(ids) => (
                            <Select
                                {...ids}
                                options={hours}
                                value={String(choice.digestHour)}
                                disabled={isBlocked}
                                onChange={(hour) => setDraft({ ...choice, digestHour: Number(hour) })}
                            />
                        )}
                    </Field>
                    <div className={layout.cluster}>
                        <Button type="submit" icon={Save} busy={busy} disabled={!isChanged}>
                            {t`Зберегти`}
                        </Button>
                        {isChanged && (
                            <Button variant="ghost" disabled={busy} onClick={() => setDraft(null)}>
                                {t`Скасувати`}
                            </Button>
                        )}
                    </div>
                </form>
            </Card>
        </div>
    );
}
