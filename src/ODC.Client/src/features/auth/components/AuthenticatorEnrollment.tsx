import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowRight, ShieldCheck, Smartphone } from "lucide-react";
import { useState, type ReactNode } from "react";
import { Controller, useForm } from "react-hook-form";
import { useNavigate } from "react-router";
import { z } from "zod";
import { ApiError, describeError } from "@/shared/api/problem";
import { usePageHold } from "@/shared/session/identity";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { CopyButton } from "@/shared/ui/CopyButton";
import { Field } from "@/shared/ui/Field";
import { OtpInput } from "@/shared/ui/OtpInput";
import { Skeleton, SkeletonGroup } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { authApi } from "@/features/auth/api/authApi";
import { completeSignIn, signInStepKeys } from "@/features/auth/lib/flow";
import { useRefusedCode } from "@/features/auth/lib/refusedCode";
import styles from "@/features/auth/pages/auth.module.css";
import { AuthHeader } from "./AuthHeader";
import { MailboxCode } from "./MailboxCode";

/**
 * Props of {@link LinkAuthenticator}.
 */
export interface LinkAuthenticatorProps {
    /** A badge above the heading (e.g. the step). */
    readonly badge?: ReactNode;
    /** Whether the sign-in survives closing the browser. */
    readonly rememberMe: boolean;
    /** Called with the recovery codes once the authenticator is linked; `RecoveryCodes` shows them and finishes the sign-in. */
    readonly onEnrolled: (codes: readonly string[]) => void;
}

/**
 * Links the authenticator app of a sign-in waiting for the second factor: QR code or key, then the first code. The codes
 * the server answers a right one with exist only in that answer, so they are handed over before anything else is loaded;
 * after a refused code the field is empty and ready for the next. After an administrator's reset the key is given only
 * once the code e-mailed to the owner is entered ({@link MailboxCode}).
 * @param props The props.
 * @returns The step.
 */
export function LinkAuthenticator({ badge, rememberMe, onEnrolled }: LinkAuthenticatorProps) {
    const { t } = useLingui();
    const navigate = useNavigate();
    // From here on: another tab may find the new sign-in before the codes are shown.
    usePageHold();
    const key = useQuery({
        queryKey: signInStepKeys.authenticator,
        queryFn: ({ signal }) => authApi.authenticatorKey(signal),
        retry: false,
        staleTime: Infinity,
        gcTime: 0,
    });

    const schema = z.object({ code: z.string().regex(/^\d{6}$/, t`Код містить 6 цифр.`) });
    const { control, handleSubmit, formState, reset, setFocus } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { code: "" },
    });
    const refuse = useRefusedCode({ reset, setFocus, checking: formState.isSubmitting });

    /**
     * Checks the first code: the authenticator is linked and the browser signed in.
     * @param values The form values.
     */
    async function enroll(values: z.infer<typeof schema>): Promise<void> {
        try {
            const { codes } = await authApi.enroll(values.code, rememberMe);
            onEnrolled(codes);
        } catch (failure) {
            if (failure instanceof ApiError && failure.code === "locked_out") {
                await navigate("/account/lockout");
                return;
            }

            toast(describeError(failure, t`Не вдалося зв'язатися з сервером. Спробуйте ще раз.`), { tone: "error" });
            refuse();
        }
    }

    const submit = handleSubmit(enroll);

    if (key.data === null) {
        return (
            <MailboxCode
                badge={badge}
                onConfirmed={async () => {
                    await key.refetch();
                }}
            />
        );
    }

    return (
        <>
            <AuthHeader
                badge={badge}
                icon={Smartphone}
                title={t`Захистіть вхід`}
                pageTitle={t`Підключення автентифікатора`}
                text={t`Двофакторна автентифікація обов'язкова для всіх.`}
            />

            <div className={styles.enroll}>
                <div className={styles.qr}>
                    {key.isPending && (
                        <SkeletonGroup>
                            <Skeleton shape="block" width="9rem" height="9rem" />
                        </SkeletonGroup>
                    )}
                    {key.data && (
                        <img
                            src={`data:image/svg+xml;charset=utf-8,${encodeURIComponent(key.data.qrCodeSvg)}`}
                            alt={t`QR-код для автентифікатора`}
                        />
                    )}
                </div>
                <ol className={styles.steps}>
                    {/* Plain text: static elements inside <Trans> are hoisted by the React Compiler and break the message id. */}
                    <li>
                        <span>{t`Встановіть Google чи Microsoft Authenticator.`}</span>
                    </li>
                    <li>
                        <span>{t`Відскануйте QR-код або введіть ключ нижче.`}</span>
                    </li>
                    <li>
                        <span>{t`Введіть 6-значний код із застосунку.`}</span>
                    </li>
                </ol>
                {key.data && (
                    <div className={styles.keyRow}>
                        <code className={styles.key}>{key.data.formattedKey}</code>
                        <CopyButton value={key.data.sharedKey} variant="ghost" size="sm">
                            {t`Скопіювати`}
                        </CopyButton>
                    </div>
                )}
            </div>

            <form className={styles.form} noValidate onSubmit={submit}>
                <Field label={t`Код із застосунку`} error={formState.errors.code?.message}>
                    {(ids) => (
                        <Controller
                            control={control}
                            name="code"
                            render={({ field }) => (
                                <OtpInput
                                    {...ids}
                                    ref={field.ref}
                                    name={field.name}
                                    value={field.value}
                                    onChange={field.onChange}
                                    onBlur={field.onBlur}
                                    onComplete={() => {
                                        if (!formState.isSubmitting) {
                                            void submit();
                                        }
                                    }}
                                    disabled={formState.isSubmitting}
                                />
                            )}
                        />
                    )}
                </Field>
                <Button type="submit" size="lg" block icon={ShieldCheck} busy={formState.isSubmitting}>
                    {t`Підтвердити й увійти`}
                </Button>
            </form>
        </>
    );
}

/**
 * Props of {@link RecoveryCodes}.
 */
export interface RecoveryCodesProps {
    /** The recovery codes. */
    readonly codes: readonly string[];
    /** A badge above the heading (e.g. the step). */
    readonly badge?: ReactNode;
    /** The label of the button that continues. */
    readonly continueText: string;
    /** Called once the person has gone on and their sign-in is loaded. */
    readonly onContinue: () => Promise<void>;
}

/**
 * The recovery codes, shown once after linking the authenticator. The sign-in is loaded only when the person goes on; a
 * failure leaves the codes in sight and the button ready for another try.
 * @param props The props.
 * @returns The step.
 */
export function RecoveryCodes({ codes, badge, continueText, onContinue }: RecoveryCodesProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [busy, setBusy] = useState(false);
    usePageHold();

    /**
     * Loads the sign-in and goes on.
     */
    async function proceed(): Promise<void> {
        setBusy(true);
        try {
            await completeSignIn(queryClient);
            await onContinue();
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося зв'язатися з сервером. Спробуйте ще раз.`), { tone: "error" });
        }

        setBusy(false);
    }

    return (
        <>
            <AuthHeader
                badge={badge}
                doneIcon={ShieldCheck}
                title={t`Автентифікатор підключено`}
                text={t`Збережіть резервні коди в надійному місці: вони знадобляться, якщо Ви втратите телефон. Кожен код діє один раз.`}
            />
            <ul className={[styles.codes, layout.stagger].join(" ")}>
                {codes.map((code) => (
                    <li key={code}>{code}</li>
                ))}
            </ul>
            <div className={styles.actions}>
                <CopyButton value={codes.join("\n")}>{t`Скопіювати коди`}</CopyButton>
                <Button iconEnd={ArrowRight} busy={busy} onClick={() => void proceed()}>
                    {continueText}
                </Button>
            </div>
        </>
    );
}

/**
 * Props of {@link AuthenticatorCodeForm}.
 */
export interface AuthenticatorCodeFormProps {
    /** Whether the sign-in survives closing the browser. */
    readonly rememberMe: boolean;
    /** The label of the button. */
    readonly submitText: string;
    /** Called once the code was right and the user is signed in. */
    readonly onVerified: () => Promise<void>;
}

/**
 * The code of the enrolled authenticator app that completes a sign-in waiting for the second factor. A code is
 * single-use, so the form never sends the same one twice: after a refusal the field is empty and has the focus.
 * @param props The props.
 * @returns The form.
 */
export function AuthenticatorCodeForm({ rememberMe, submitText, onVerified }: AuthenticatorCodeFormProps) {
    const { t } = useLingui();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const schema = z.object({ code: z.string().regex(/^\d{6}$/, t`Код містить 6 цифр.`) });
    const { control, handleSubmit, formState, reset, setFocus } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { code: "" },
    });
    const refuse = useRefusedCode({ reset, setFocus, checking: formState.isSubmitting });

    /**
     * Checks the code.
     * @param values The form values.
     */
    async function verify(values: z.infer<typeof schema>): Promise<void> {
        try {
            await authApi.twoFactor(values.code, rememberMe);
            await completeSignIn(queryClient);
            await onVerified();
        } catch (failure) {
            if (failure instanceof ApiError && failure.code === "locked_out") {
                await navigate("/account/lockout");
                return;
            }

            toast(describeError(failure, t`Не вдалося зв'язатися з сервером. Спробуйте ще раз.`), { tone: "error" });
            refuse();
        }
    }

    const submit = handleSubmit(verify);

    return (
        <form className={styles.form} noValidate onSubmit={submit}>
            <Field label={t`Код підтвердження`} error={formState.errors.code?.message}>
                {(ids) => (
                    <Controller
                        control={control}
                        name="code"
                        render={({ field }) => (
                            <OtpInput
                                {...ids}
                                ref={field.ref}
                                name={field.name}
                                value={field.value}
                                onChange={field.onChange}
                                onBlur={field.onBlur}
                                onComplete={() => {
                                    if (!formState.isSubmitting) {
                                        void submit();
                                    }
                                }}
                                disabled={formState.isSubmitting}
                                autoFocus
                            />
                        )}
                    />
                )}
            </Field>
            <Button type="submit" size="lg" block icon={ShieldCheck} busy={formState.isSubmitting}>
                {submitText}
            </Button>
        </form>
    );
}
