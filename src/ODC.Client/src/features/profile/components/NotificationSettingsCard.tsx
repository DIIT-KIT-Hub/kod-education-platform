import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { MailCheck, RefreshCw, Save } from "lucide-react";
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
import { saveNotificationSettings, type EmailChoice } from "@/features/profile/api/profileApi";
import styles from "./NotificationSettingsCard.module.css";

/**
 * A choice that is not saved yet, with the settings it was made on: it is asked about again when these are no longer the
 * saved ones.
 */
interface Draft {
    /** The choice. */
    readonly choice: EmailChoice;
    /** The settings on the page when the person began to change them. */
    readonly base: EmailChoice;
}

/**
 * A row of the table: a category, the field of the settings that keeps its choice and what belongs to it.
 */
interface CategoryRow {
    /** The category. */
    readonly category: NotificationCategory;
    /** The field. */
    readonly field: "documentsAction" | "documentsProgress" | "deals" | "chats" | "news" | "requests" | "exchange";
    /** What belongs to the category. */
    readonly hint: MessageDescriptor;
}

/**
 * The rows of the table in their order.
 */
const rows: readonly CategoryRow[] = [
    { category: "DocumentsAction", field: "documentsAction", hint: msg`Настала Ваша черга підписати` },
    { category: "DocumentsProgress", field: "documentsProgress", hint: msg`Ваш документ підписали або відхилили` },
    { category: "Deals", field: "deals", hint: msg`Вас додали до угоди, з'явився документ або запропонований файл` },
    { category: "Chats", field: "chats", hint: msg`Нові повідомлення, без їхнього тексту` },
    { category: "News", field: "news", hint: msg`Відповіді на Ваші коментарі` },
    { category: "Requests", field: "requests", hint: msg`Відповіді, статус, призначення виконавця` },
    { category: "Exchange", field: "exchange", hint: msg`Великий файл готовий, імпорт перевірено або завершено` },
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
    deals,
    chats,
    news,
    requests,
    exchange,
}: NotificationSettingsDto): EmailChoice {
    return { emailEnabled, digestHour, documentsAction, documentsProgress, deals, chats, news, requests, exchange };
}

/**
 * Whether two choices are the same.
 * @param one A choice.
 * @param other Another choice.
 * @returns True when nothing differs.
 */
function isSame(one: EmailChoice, other: EmailChoice): boolean {
    return (
        one.emailEnabled === other.emailEnabled &&
        one.digestHour === other.digestHour &&
        rows.every(({ field }) => one[field] === other[field])
    );
}

/**
 * Puts what the person changed on top of the saved settings: a field they left alone keeps its saved value.
 * @param draft The choice with the settings it was made on.
 * @param saved The saved settings.
 * @returns The choice on the saved settings.
 */
function rebase({ choice, base }: Draft, saved: EmailChoice): EmailChoice {
    const next = { ...saved };
    if (choice.emailEnabled !== base.emailEnabled) {
        next.emailEnabled = choice.emailEnabled;
    }

    if (choice.digestHour !== base.digestHour) {
        next.digestHour = choice.digestHour;
    }

    for (const { field } of rows) {
        if (choice[field] !== base[field]) {
            next[field] = choice[field];
        }
    }

    return next;
}

/**
 * The e-mails about notifications: the main switch, a choice for every category and the hour of the digest. A choice made
 * while the switch is off, the address is not proven or the server sends no e-mails is kept for later. When the settings
 * change elsewhere under an unsaved choice, the form shows the current ones and the person decides about their choice.
 * @param props The settings as the server keeps them.
 * @returns The card.
 */
export function NotificationSettingsCard({ settings }: { readonly settings: NotificationSettingsDto }) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const group = useId();
    const [draft, setDraft] = useState<Draft | null>(null);
    const [busy, setBusy] = useState(false);

    const saved = choiceOf(settings);
    const wanted = draft ? rebase(draft, saved) : saved;
    const isChanged = !isSame(wanted, saved);
    const isOutdated = !busy && isChanged && draft !== null && !isSame(draft.base, saved);
    const choice = isOutdated ? saved : wanted;
    const isLocked = busy || isOutdated;
    const isBlocked = isLocked || !choice.emailEnabled;
    useUnsavedChanges(() => isChanged);

    /**
     * Changes the choice on the page.
     * @param next The new choice.
     */
    function change(next: EmailChoice): void {
        setDraft({ choice: next, base: saved });
    }

    /**
     * Describes what the person chose otherwise than the settings are now.
     * @returns A line for every difference.
     */
    function describeWanted(): string[] {
        const lines = rows
            .filter(({ field }) => wanted[field] !== saved[field])
            .map(({ category, field }) => {
                const title = t(notificationCategoryNames[category]);
                const mode = modes.find(([value]) => value === wanted[field]);
                return `${title}: ${mode ? t(mode[1]) : ""}`;
            });
        if (wanted.digestHour !== saved.digestHour) {
            lines.push(`${t`Година зведення`}: ${hours[wanted.digestHour]?.label ?? ""}`);
        }

        if (wanted.emailEnabled !== saved.emailEnabled) {
            lines.unshift(`${t`Надсилати листи про сповіщення`}: ${wanted.emailEnabled ? t`Так` : t`Ні`}`);
        }

        return lines;
    }

    /**
     * Saves the choice on the settings the page shows, unless they changed meanwhile: then the page tells so.
     */
    async function save(): Promise<void> {
        if (busy || !isChanged) {
            return;
        }

        setBusy(true);
        try {
            const isSaved = await saveNotificationSettings(queryClient, settings, (current) =>
                // The other channels may have been changed meanwhile: they are no part of this choice.
                isSame(choiceOf(current), saved) ? wanted : null,
            );
            if (isSaved) {
                setDraft(null);
                toast(t`Налаштування сповіщень збережено`);
            }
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
                <form
                    className={layout.stackLg}
                    noValidate
                    onSubmit={(event: SyntheticEvent) => {
                        event.preventDefault();
                        if (!isOutdated) {
                            void save();
                        }
                    }}
                >
                    {isOutdated && (
                        <Alert icon={RefreshCw} title={t`Налаштування змінили в іншій вкладці або на іншому пристрої`}>
                            <div className={layout.stackSm}>
                                <p>{t`Нижче — поточні налаштування. Ваш вибір ще не збережено:`}</p>
                                <ul>
                                    {describeWanted().map((line) => (
                                        <li key={line}>{line}</li>
                                    ))}
                                </ul>
                                <div className={layout.cluster}>
                                    <Button variant="secondary" onClick={() => void save()}>
                                        {t`Застосувати мій вибір`}
                                    </Button>
                                    <Button variant="ghost" onClick={() => setDraft(null)}>
                                        {t`Залишити поточні`}
                                    </Button>
                                </div>
                            </div>
                        </Alert>
                    )}
                    <Checkbox
                        checked={choice.emailEnabled}
                        disabled={isLocked}
                        hint={t`Вимкніть, щоб не отримувати жодного листа про сповіщення.`}
                        onChange={(event) => change({ ...choice, emailEnabled: event.target.checked })}
                    >
                        {t`Надсилати листи про сповіщення`}
                    </Checkbox>
                    <div className={styles.scroll}>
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
                                                        onChange={() => change({ ...choice, [field]: mode })}
                                                    >
                                                        <span className={layout.visuallyHidden}>{`${title}: `}</span>
                                                        <span className={styles.mode}>{t(name)}</span>
                                                    </Checkbox>
                                                </td>
                                            ))}
                                        </tr>
                                    );
                                })}
                            </tbody>
                        </table>
                    </div>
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
                                onChange={(hour) => change({ ...choice, digestHour: Number(hour) })}
                            />
                        )}
                    </Field>
                    <div className={layout.cluster}>
                        <Button type="submit" icon={Save} busy={busy} disabled={!isChanged || isOutdated}>
                            {t`Зберегти`}
                        </Button>
                        {isChanged && !isOutdated && (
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
