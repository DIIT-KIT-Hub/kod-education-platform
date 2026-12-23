import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { ArrowRight, ShieldAlert, ShieldCheck, Smartphone } from "lucide-react";
import { useRef, useState } from "react";
import { ApiError, describeError } from "@/shared/api/problem";
import type { AuthenticatorDraftDto } from "@/shared/api/schema";
import { useReveal } from "@/shared/lib/reveal";
import { profileKeys } from "@/shared/session/profile";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { CopyButton } from "@/shared/ui/CopyButton";
import { Field } from "@/shared/ui/Field";
import { OtpInput } from "@/shared/ui/OtpInput";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { profileApi } from "@/features/profile/api/profileApi";
import styles from "./AuthenticatorCard.module.css";

/**
 * Where the replacement of the authenticator stands; "cancelled": the button that began it takes the focus back.
 */
type Step =
    | { readonly kind: "closed" | "cancelled" | "proof" }
    | { readonly kind: "connect"; readonly draft: AuthenticatorDraftDto };

/**
 * Props of {@link AuthenticatorCard}.
 */
export interface AuthenticatorCardProps {
    /** Whether the account has an authenticator. */
    readonly twoFactorEnabled: boolean;
    /** Called with the new recovery codes once the new authenticator is connected (they are shown once). */
    readonly onReplaced: (codes: readonly string[]) => void;
}

/**
 * The second factor and its replacement: the former authenticator (or a recovery code when the telephone is lost) confirms
 * that it is the owner, then the new application is connected with its first code.
 * @param props The props.
 * @returns The card.
 */
export function AuthenticatorCard({ twoFactorEnabled, onReplaced }: AuthenticatorCardProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [step, setStep] = useState<Step>({ kind: "closed" });
    const shown = useReveal(step.kind === "connect" ? step : null);
    const waiting = step.kind === "closed" || step.kind === "cancelled";

    /**
     * Hands over the new recovery codes and loads the state of the account again.
     * @param codes The codes.
     */
    async function finish(codes: readonly string[]): Promise<void> {
        setStep({ kind: "closed" });
        onReplaced(codes);
        toast(t`Новий автентифікатор підключено. Збережіть нові резервні коди.`);
        await queryClient.invalidateQueries({ queryKey: profileKeys.all });
    }

    return (
        <Card title={t`Двофакторна автентифікація`} subtitle={t`Код із застосунку-автентифікатора під час кожного входу.`}>
            <div className={layout.cluster}>
                {twoFactorEnabled ? (
                    <Badge tone="inverse" icon={ShieldCheck}>
                        {t`Увімкнено`}
                    </Badge>
                ) : (
                    <Badge tone="danger" icon={ShieldAlert}>
                        {t`Не налаштовано`}
                    </Badge>
                )}
            </div>
            {waiting && (
                <p className={[layout.textSm, layout.muted].join(" ")}>
                    {t`Змінили телефон? Перенесіть вхід на новий автентифікатор тут. Якщо немає ні старого телефону, ні резервних кодів, автентифікатор скине адміністратор.`}
                </p>
            )}
            {waiting && twoFactorEnabled && (
                <div>
                    <Button
                        variant="secondary"
                        icon={Smartphone}
                        autoFocus={step.kind === "cancelled"}
                        onClick={() => setStep({ kind: "proof" })}
                    >
                        {t`Замінити автентифікатор`}
                    </Button>
                </div>
            )}
            {step.kind === "proof" && (
                <ProofForm onProved={(draft) => setStep({ kind: "connect", draft })} onCancel={() => setStep({ kind: "cancelled" })} />
            )}
            {step.kind === "connect" && (
                <div ref={shown}>
                    <ConnectForm
                        draft={step.draft}
                        onConnected={finish}
                        onExpired={() => setStep({ kind: "proof" })}
                        onCancel={() => setStep({ kind: "cancelled" })}
                    />
                </div>
            )}
        </Card>
    );
}

/**
 * Props of {@link ProofForm}.
 */
interface ProofFormProps {
    /** Called with the new key once the former second factor is confirmed. */
    readonly onProved: (draft: AuthenticatorDraftDto) => void;
    /** Called when the person gives up. */
    readonly onCancel: () => void;
}

/**
 * The first step: a code of the former authenticator or a recovery code.
 * @param props The props.
 * @returns The form.
 */
function ProofForm({ onProved, onCancel }: ProofFormProps) {
    const { t } = useLingui();
    const [code, setCode] = useState("");
    const [error, setError] = useState<string>();
    const [busy, setBusy] = useState(false);
    const input = useRef<HTMLInputElement>(null);

    /**
     * Confirms the former second factor and gets the new key.
     */
    async function prove(): Promise<void> {
        if (code.trim() === "") {
            setError(t`Введіть код із застосунку або резервний код.`);
            input.current?.focus();
            return;
        }

        setBusy(true);
        try {
            onProved(await profileApi.startAuthenticator(code.trim()));
        } catch (failure) {
            setError(describeError(failure, t`Не вдалося перевірити код. Спробуйте ще раз.`));
            setCode("");
            setBusy(false);
            input.current?.focus();
        }
    }

    return (
        <form
            className={styles.form}
            noValidate
            onSubmit={(event) => {
                event.preventDefault();
                void prove();
            }}
        >
            <Field
                label={t`Код із попереднього автентифікатора або резервний код`}
                hint={t`Старого телефону вже немає? Введіть один із резервних кодів: він діє один раз.`}
                error={error}
            >
                {(ids) => (
                    <TextInput
                        {...ids}
                        ref={input}
                        value={code}
                        maxLength={64}
                        autoComplete="one-time-code"
                        readOnly={busy}
                        autoFocus
                        onChange={(event) => {
                            setCode(event.target.value);
                            setError(undefined);
                        }}
                    />
                )}
            </Field>
            <div className={layout.cluster}>
                <Button type="submit" variant="secondary" iconEnd={ArrowRight} busy={busy}>
                    {t`Продовжити`}
                </Button>
                <Button variant="ghost" disabled={busy} onClick={onCancel}>
                    {t`Скасувати`}
                </Button>
            </div>
        </form>
    );
}

/**
 * Props of {@link ConnectForm}.
 */
interface ConnectFormProps {
    /** The new key with its token. */
    readonly draft: AuthenticatorDraftDto;
    /** Called with the new recovery codes once the new application is connected. */
    readonly onConnected: (codes: readonly string[]) => Promise<void>;
    /** Called when the key came out of date: the replacement begins anew. */
    readonly onExpired: () => void;
    /** Called when the person gives up (the former authenticator still works). */
    readonly onCancel: () => void;
}

/**
 * The second step: the QR code (or the key) for the new application and its first code.
 * @param props The props.
 * @returns The form.
 */
function ConnectForm({ draft, onConnected, onExpired, onCancel }: ConnectFormProps) {
    const { t } = useLingui();
    const [code, setCode] = useState("");
    const [error, setError] = useState<string>();
    const [busy, setBusy] = useState(false);
    const input = useRef<HTMLInputElement>(null);

    /**
     * Connects the new application; the former one and the former recovery codes stop working.
     */
    async function connect(): Promise<void> {
        if (code.length !== 6) {
            setError(t`Введіть 6 цифр із застосунку-автентифікатора.`);
            input.current?.focus();
            return;
        }

        setBusy(true);
        try {
            const { codes } = await profileApi.replaceAuthenticator(draft.token, code);
            await onConnected(codes);
        } catch (failure) {
            const message = describeError(failure, t`Не вдалося підключити автентифікатор. Спробуйте ще раз.`);
            if (failure instanceof ApiError && failure.code === "authenticator_draft_expired") {
                toast(message, { tone: "error" });
                onExpired();
                return;
            }

            setError(message);
            setCode("");
            setBusy(false);
            input.current?.focus();
        }
    }

    return (
        <form
            className={styles.form}
            noValidate
            onSubmit={(event) => {
                event.preventDefault();
                void connect();
            }}
        >
            <p className={[layout.textSm, layout.muted].join(" ")}>
                {t`Відскануйте QR-код новим застосунком або введіть у ньому ключ. Доки Ви не введете перший код, діє попередній автентифікатор.`}
            </p>
            <div className={styles.qr}>
                <img
                    src={`data:image/svg+xml;charset=utf-8,${encodeURIComponent(draft.setup.qrCodeSvg)}`}
                    alt={t`QR-код для автентифікатора`}
                />
            </div>
            <div className={layout.cluster}>
                <code className={styles.key}>{draft.setup.formattedKey}</code>
                <CopyButton value={draft.setup.sharedKey} variant="ghost" size="sm">
                    {t`Скопіювати`}
                </CopyButton>
            </div>
            <Field
                label={t`Код із нового застосунку`}
                hint={t`Попередній автентифікатор і старі резервні коди перестануть діяти, а входи на інших пристроях завершаться.`}
                error={error}
            >
                {(ids) => (
                    <OtpInput
                        {...ids}
                        ref={input}
                        value={code}
                        autoFocus
                        onChange={(value) => {
                            // Not disabled while a code is checked: the field would lose the focus the next one needs.
                            if (!busy) {
                                setCode(value);
                                setError(undefined);
                            }
                        }}
                    />
                )}
            </Field>
            <div className={layout.cluster}>
                <Button type="submit" variant="secondary" icon={ShieldCheck} busy={busy}>
                    {t`Підключити новий автентифікатор`}
                </Button>
                <Button variant="ghost" disabled={busy} onClick={onCancel}>
                    {t`Скасувати`}
                </Button>
            </div>
        </form>
    );
}
