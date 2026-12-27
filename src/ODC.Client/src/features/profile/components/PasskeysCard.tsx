import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Fingerprint, Plus, Trash2 } from "lucide-react";
import { useRef, useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { PasskeyDto } from "@/shared/api/schema";
import { formatDate, formatDateTime } from "@/shared/i18n/format";
import { pageOf } from "@/shared/lib/pagedList";
import { createPasskey, passkeyRefusal, supportsPasskeys } from "@/shared/lib/passkeys";
import { insideQuotes } from "@/shared/lib/quotes";
import { passkeysQuery } from "@/shared/session/profile";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { Field } from "@/shared/ui/Field";
import { Icon } from "@/shared/ui/Icon";
import { List, ListItem } from "@/shared/ui/List";
import { OtpInput } from "@/shared/ui/OtpInput";
import { Pager } from "@/shared/ui/Pager";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { profileApi } from "@/features/profile/api/profileApi";
import styles from "./PasskeysCard.module.css";

/**
 * The most passkeys of an account (the server's Passkey.MaxPerAccount).
 */
const maxPasskeys = 10;

/**
 * The longest name of a passkey (the server's Passkey.NameMaxLength).
 */
const maxNameLength = 64;

/**
 * The person's passkeys: the list with a button to remove each, and a button that opens the form of a new one (added after
 * the authenticator code is confirmed).
 * @param props Whether the account has an authenticator (adding a passkey asks for its code).
 * @returns The card.
 */
export function PasskeysCard({ twoFactorEnabled }: { readonly twoFactorEnabled: boolean }) {
    const { t } = useLingui();
    const passkeys = useQuery({ ...passkeysQuery, meta: { loadErrors: "quiet" } });
    const full = (passkeys.data?.length ?? 0) >= maxPasskeys;
    // "closed": the form was open, so the button that opened it takes the focus back.
    const [form, setForm] = useState<"untouched" | "open" | "closed">("untouched");
    const [page, setPage] = useState(1);
    const listed = pageOf(passkeys.data ?? [], page, 10);

    return (
        <Card
            className={styles.card}
            title={t`Ключі доступу`}
            subtitle={t`Вхід без пароля й коду: за відбитком пальця, обличчям або PIN-кодом пристрою. На підробленому сайті такий ключ (passkey) не спрацює.`}
        >
            {passkeys.isError && (
                <p className={[layout.textSm, layout.muted].join(" ")}>
                    {describeError(passkeys.error, t`Не вдалося завантажити ключі доступу.`)}
                </p>
            )}
            {passkeys.data?.length === 0 && <p className={[layout.textSm, layout.muted].join(" ")}>{t`Ключів доступу ще немає.`}</p>}
            {listed.totalCount > 0 && (
                <List>
                    {listed.items.map((passkey) => (
                        <PasskeyRow key={passkey.id} passkey={passkey} />
                    ))}
                </List>
            )}
            <Pager page={listed.page} pageSize={listed.pageSize} totalCount={listed.totalCount} onPage={setPage} />
            {!supportsPasskeys() && (
                <p className={[layout.textSm, layout.muted].join(" ")}>
                    {t`Цей браузер не підтримує ключі доступу. Додайте ключ в іншому браузері або оновіть цей.`}
                </p>
            )}
            {supportsPasskeys() && full && (
                <p
                    className={[layout.textSm, layout.muted].join(" ")}
                >{t`Це найбільша кількість ключів. Щоб додати новий, видаліть непотрібний.`}</p>
            )}
            {supportsPasskeys() &&
                passkeys.data &&
                !full &&
                twoFactorEnabled &&
                (form === "open" ? (
                    <NewPasskey onClose={() => setForm("closed")} />
                ) : (
                    <div>
                        <Button variant="secondary" icon={Plus} autoFocus={form === "closed"} onClick={() => setForm("open")}>
                            {t`Додати ключ доступу`}
                        </Button>
                    </div>
                ))}
        </Card>
    );
}

/**
 * A passkey of the list.
 * @param props The passkey.
 * @returns The row.
 */
function PasskeyRow({ passkey }: { readonly passkey: PasskeyDto }) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [busy, setBusy] = useState(false);
    const name = insideQuotes(passkey.name);
    const added = formatDate(passkey.createdAt);
    const used = formatDateTime(passkey.lastUsedAt);

    /**
     * Removes the passkey after a confirmation (the server also asks for a fresh second factor: `fetchWithStepUp`).
     */
    async function remove(): Promise<void> {
        const confirmed = await confirm({
            title: t`Видалити ключ доступу «${name}»?`,
            text: t`Увійти з ним більше не вдасться. Якщо пристрій загублено, вийдіть також на інших пристроях.`,
            confirmText: t`Видалити ключ доступу`,
            danger: true,
        });
        if (!confirmed) {
            return;
        }

        setBusy(true);
        try {
            await profileApi.removePasskey(passkey.id);
            toast(t`Ключ доступу видалено`);
            // The pressed button goes with its row.
            document.querySelector<HTMLElement>("h1")?.focus({ preventScroll: true });
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося видалити ключ доступу. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setBusy(false);
            await queryClient.invalidateQueries({ queryKey: passkeysQuery.queryKey });
        }
    }

    return (
        <ListItem
            start={<Icon icon={Fingerprint} />}
            title={passkey.name}
            meta={passkey.lastUsedAt ? t`Додано ${added} · Останній вхід ${used}` : t`Додано ${added} · Ще не використовувався`}
            end={
                <span className={layout.cluster}>
                    {passkey.isSynced && <Badge>{t`Синхронізується`}</Badge>}
                    <Button variant="ghost" size="sm" icon={Trash2} iconOnly busy={busy} onClick={() => void remove()}>
                        {t`Видалити ключ доступу «${name}»`}
                    </Button>
                </span>
            }
        />
    );
}

/**
 * The form of a new passkey: its name and the authenticator code, then the browser asks the device. It closes once the
 * passkey is added.
 * @param props What to call when the form is done with.
 * @returns The form.
 */
function NewPasskey({ onClose }: { readonly onClose: () => void }) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [name, setName] = useState("");
    const [code, setCode] = useState("");
    const [errors, setErrors] = useState<{ readonly name?: string; readonly code?: string }>({});
    const [busy, setBusy] = useState(false);
    const nameInput = useRef<HTMLInputElement>(null);
    const codeInput = useRef<HTMLInputElement>(null);

    /**
     * Confirms the code, asks the device for a passkey and adds it.
     */
    async function add(): Promise<void> {
        const found = {
            ...(!name.trim() && { name: t`Назвіть ключ, щоб потім упізнати його в списку.` }),
            ...(code.length !== 6 && { code: t`Введіть 6 цифр із застосунку-автентифікатора.` }),
        };
        setErrors(found);
        if (found.name || found.code) {
            (found.name ? nameInput : codeInput).current?.focus();
            return;
        }

        setBusy(true);
        try {
            const { options } = await profileApi.passkeyOptions(code);
            await profileApi.addPasskey(await createPasskey(options), name.trim());
            toast(t`Ключ доступу додано`);
            onClose();
            await queryClient.invalidateQueries({ queryKey: passkeysQuery.queryKey });
        } catch (failure) {
            const refusal = passkeyRefusal(failure);
            if (refusal === "exists") {
                toast(t`На цьому пристрої вже є ключ доступу до Вашого облікового запису.`, { tone: "warning" });
            } else if (refusal === "cancelled") {
                toast(t`Ключ доступу не створено. Щоб спробувати ще раз, введіть наступний код із застосунку.`, { tone: "warning" });
            } else {
                toast(describeError(failure, t`Не вдалося додати ключ доступу. Спробуйте ще раз.`), { tone: "error" });
            }

            codeInput.current?.focus();
        } finally {
            setCode("");
            setBusy(false);
        }
    }

    return (
        <form
            className={styles.form}
            aria-label={t`Новий ключ доступу`}
            noValidate
            onSubmit={(event) => {
                event.preventDefault();
                void add();
            }}
        >
            <div className={styles.fields}>
                <Field label={t`Назва нового ключа`} error={errors.name}>
                    {(ids) => (
                        <TextInput
                            {...ids}
                            ref={nameInput}
                            value={name}
                            maxLength={maxNameLength}
                            placeholder={t`Робочий ноутбук`}
                            disabled={busy}
                            autoFocus
                            onChange={(event) => {
                                setName(event.target.value);
                                setErrors({ ...errors, name: undefined });
                            }}
                        />
                    )}
                </Field>
                <Field label={t`Код із застосунку-автентифікатора`} error={errors.code}>
                    {(ids) => (
                        <OtpInput
                            {...ids}
                            ref={codeInput}
                            value={code}
                            onChange={(value) => {
                                // Not disabled while a code is checked: the field would lose the focus the next one needs.
                                if (!busy) {
                                    setCode(value);
                                    setErrors({ ...errors, code: undefined });
                                }
                            }}
                        />
                    )}
                </Field>
            </div>
            <div className={layout.cluster}>
                <Button type="submit" variant="secondary" icon={Plus} busy={busy}>
                    {t`Додати ключ доступу`}
                </Button>
                <Button variant="ghost" disabled={busy} onClick={onClose}>
                    {t`Скасувати`}
                </Button>
            </div>
        </form>
    );
}
