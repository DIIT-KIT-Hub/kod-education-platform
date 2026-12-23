import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { Check, Mail } from "lucide-react";
import { useState, type ReactNode } from "react";
import { useForm } from "react-hook-form";
import { z } from "zod";
import { ApiError, describeError } from "@/shared/api/problem";
import { isEmailCode, normalizeEmailCode } from "@/shared/lib/emailCode";
import { Button } from "@/shared/ui/Button";
import { Field } from "@/shared/ui/Field";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { authApi } from "@/features/auth/api/authApi";
import styles from "@/features/auth/pages/auth.module.css";
import { AuthHeader } from "./AuthHeader";

/**
 * Props of {@link MailboxCode}.
 */
export interface MailboxCodeProps {
    /** A badge above the heading (e.g. the step). */
    readonly badge?: ReactNode;
    /** Called once the code was right: the authenticator may be linked in this browser. */
    readonly onConfirmed: () => Promise<void>;
}

/**
 * The step before a new authenticator is linked after an administrator reset the former one: a code sent to the account's
 * address, since the password alone does not prove the owner then (audit AUTH-02).
 * @param props The props.
 * @returns The step.
 */
export function MailboxCode({ badge, onConfirmed }: MailboxCodeProps) {
    const { t } = useLingui();
    const [token, setToken] = useState<string | null>(null);
    const [sending, setSending] = useState(false);
    const schema = z.object({ code: z.string().refine(isEmailCode, t`Введіть шість цифр із листа.`) });
    const { register, handleSubmit, formState, reset, setError } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { code: "" },
    });

    /**
     * Asks the server to e-mail a code; the code of the previous e-mail stays valid too.
     */
    async function send(): Promise<void> {
        setSending(true);
        try {
            const sent = await authApi.sendAuthenticatorCode(token);
            setToken(sent.token);
            reset({ code: "" });
            toast(t`Код надіслано. Перевірте пошту.`);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося надіслати код. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setSending(false);
        }
    }

    /**
     * Checks the typed code.
     * @param values The form values.
     */
    async function confirm(values: z.infer<typeof schema>): Promise<void> {
        if (token === null) {
            return;
        }

        try {
            await authApi.confirmAuthenticatorCode(token, normalizeEmailCode(values.code));
            await onConfirmed();
        } catch (failure) {
            if (failure instanceof ApiError && failure.code === "email_code_invalid") {
                reset({ code: "" });
                setError("code", { message: failure.detail || t`Код неправильний.` }, { shouldFocus: true });
                return;
            }

            if (failure instanceof ApiError && failure.code === "email_confirmation_invalid") {
                setToken(null);
            }

            toast(describeError(failure, t`Не вдалося перевірити код. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    return (
        <>
            <AuthHeader
                badge={badge}
                icon={Mail}
                title={t`Підтвердьте, що це Ви`}
                pageTitle={t`Підключення автентифікатора`}
                text={t`Адміністратор скинув Ваш автентифікатор. Щоб підключити новий, введіть код, який кабінет надішле на електронну пошту Вашого облікового запису.`}
            />
            {token !== null && (
                <form className={styles.form} noValidate onSubmit={handleSubmit(confirm)}>
                    <Field
                        label={t`Код із листа`}
                        hint={t`Код діє 10 хвилин. Підійде й код із попереднього листа.`}
                        error={formState.errors.code?.message}
                    >
                        {(ids) => (
                            <TextInput
                                {...ids}
                                {...register("code")}
                                inputMode="numeric"
                                autoComplete="one-time-code"
                                maxLength={16}
                                autoFocus
                            />
                        )}
                    </Field>
                    <Button type="submit" size="lg" block icon={Check} busy={formState.isSubmitting}>
                        {t`Підтвердити код`}
                    </Button>
                </form>
            )}
            <Button
                variant={token === null ? "primary" : "secondary"}
                size="lg"
                block
                busy={sending}
                disabled={formState.isSubmitting}
                onClick={() => void send()}
            >
                {token === null ? t`Надіслати код` : t`Надіслати код ще раз`}
            </Button>
            <p className={styles.note}>
                {t`Немає доступу до цієї пошти? Зверніться до адміністратора: він змінить адресу облікового запису.`}
            </p>
        </>
    );
}
