import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Fingerprint, Plus, Trash2 } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { PasskeyDto } from "@/shared/api/schema";
import { formatDate, formatDateTime } from "@/shared/i18n/format";
import { createPasskey, passkeyRefusal, supportsPasskeys } from "@/shared/lib/passkeys";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { Field } from "@/shared/ui/Field";
import { Icon } from "@/shared/ui/Icon";
import { List, ListItem } from "@/shared/ui/List";
import { OtpInput } from "@/shared/ui/OtpInput";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { passkeysQuery, profileApi } from "@/features/profile/api/profileApi";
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
 * The person's passkeys: the list with a button to remove each, and a new one after the authenticator code is confirmed.
 * @param props Whether the account has an authenticator (adding a passkey asks for its code).
 * @returns The card.
 */
export function PasskeysCard({ twoFactorEnabled }: { readonly twoFactorEnabled: boolean }) {
    const { t } = useLingui();
    const passkeys = useQuery(passkeysQuery);
    const full = (passkeys.data?.length ?? 0) >= maxPasskeys;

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
            {passkeys.data && passkeys.data.length > 0 && (
                <List>
                    {passkeys.data.map((passkey) => (
                        <PasskeyRow key={passkey.id} passkey={passkey} />
                    ))}
                </List>
            )}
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
            {supportsPasskeys() && passkeys.data && !full && twoFactorEnabled && <NewPasskey />}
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
    const name = passkey.name;
    const added = formatDate(passkey.createdAt);
    const used = formatDateTime(passkey.lastUsedAt);

    /**
     * Removes the passkey after a confirmation.
     */
    async function remove(): Promise<void> {
        const confirmed = await confirm({
            title: t`Видалити ключ «${name}»?`,
            text: t`Увійти з ним більше не вдасться. Якщо пристрій загублено, завершіть також входи на інших пристроях.`,
            confirmText: t`Видалити ключ`,
            danger: true,
        });
        if (!confirmed) {
            return;
        }

        setBusy(true);
        try {
            await profileApi.removePasskey(passkey.id);
            toast(t`Ключ доступу видалено`);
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
            title={name}
            meta={passkey.lastUsedAt ? t`Додано ${added} · Останній вхід ${used}` : t`Додано ${added} · Ще не використовувався`}
            end={
                <span className={layout.cluster}>
                    {passkey.isSynced && <Badge>{t`Синхронізується`}</Badge>}
                    <Button variant="ghost" size="sm" icon={Trash2} iconOnly busy={busy} onClick={() => void remove()}>
                        {t`Видалити ключ «${name}»`}
                    </Button>
                </span>
            }
        />
    );
}

/**
 * The form of a new passkey: its name and the authenticator code, then the browser asks the device.
 * @returns The form.
 */
function NewPasskey() {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [name, setName] = useState("");
    const [code, setCode] = useState("");
    const [busy, setBusy] = useState(false);

    /**
     * Confirms the code, asks the device for a passkey and adds it.
     */
    async function add(): Promise<void> {
        if (!name.trim()) {
            toast(t`Назвіть ключ, щоб потім упізнати його в списку.`, { tone: "warning" });
            return;
        }

        if (code.length !== 6) {
            toast(t`Введіть 6 цифр із застосунку-автентифікатора.`, { tone: "warning" });
            return;
        }

        setBusy(true);
        try {
            const { options } = await profileApi.passkeyOptions(code);
            await profileApi.addPasskey(await createPasskey(options), name.trim());
            setName("");
            toast(t`Ключ доступу додано`);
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
            <Field label={t`Назва нового ключа`}>
                {(ids) => (
                    <TextInput
                        {...ids}
                        value={name}
                        maxLength={maxNameLength}
                        placeholder={t`Наприклад, Робочий ноутбук`}
                        disabled={busy}
                        onChange={(event) => setName(event.target.value)}
                    />
                )}
            </Field>
            <Field label={t`Код із застосунку-автентифікатора`}>
                {(ids) => <OtpInput {...ids} value={code} onChange={setCode} disabled={busy} />}
            </Field>
            <Button type="submit" icon={Plus} busy={busy}>
                {t`Додати ключ`}
            </Button>
        </form>
    );
}
