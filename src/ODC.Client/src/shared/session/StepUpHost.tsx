import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Fingerprint, ShieldCheck } from "lucide-react";
import { useRef, useState, useSyncExternalStore } from "react";
import { api } from "@/shared/api/client";
import { describeError, unwrap } from "@/shared/api/problem";
import { settleStepUp, stepUpAsked, subscribeStepUp } from "@/shared/api/stepUp";
import { passkeyRefusal, supportsPasskeys, usePasskey as askForPasskey } from "@/shared/lib/passkeys";
import { passkeysQuery } from "@/shared/session/profile";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { OtpInput } from "@/shared/ui/OtpInput";
import { toast } from "@/shared/ui/Toast";

/**
 * The dialog that asks for the second factor when the server allows an action only after a fresh confirmation; rendered once
 * by the application root. After the confirmation the refused request goes on by itself (`fetchWithStepUp`).
 * @returns The dialog.
 */
export function StepUpHost() {
    const { t } = useLingui();
    const asked = useSyncExternalStore(subscribeStepUp, stepUpAsked);
    const [busy, setBusy] = useState(false);

    return (
        <Dialog
            open={asked}
            onClose={() => settleStepUp(false)}
            locked={busy}
            title={t`Підтвердьте, що це Ви`}
            description={t`Дія впливає на безпеку, тому її треба підтвердити. Наступні 10 хвилин кабінет у цьому браузері більше про це не проситиме.`}
        >
            {asked && <StepUpForm busy={busy} onBusy={setBusy} />}
        </Dialog>
    );
}

/**
 * Props of {@link StepUpForm}.
 */
interface StepUpFormProps {
    /** Whether a confirmation is being checked. */
    readonly busy: boolean;
    /** Called when a check begins and ends (the dialog stays open meanwhile). */
    readonly onBusy: (busy: boolean) => void;
}

/**
 * The code of the authenticator app, or a passkey for whoever has one.
 * @param props The props.
 * @returns The form.
 */
function StepUpForm({ busy, onBusy }: StepUpFormProps) {
    const { t } = useLingui();
    const [code, setCode] = useState("");
    const [error, setError] = useState<string>();
    const codeInput = useRef<HTMLInputElement>(null);
    // Without the list the code is still there, so a failed load says nothing.
    const passkeys = useQuery({ ...passkeysQuery, enabled: supportsPasskeys(), meta: { loadErrors: "quiet" } });

    /**
     * Confirms with the code; a refused one leaves the field empty for the next.
     * @param value The code.
     */
    async function confirmWithCode(value: string): Promise<void> {
        if (busy) {
            return;
        }

        if (value.length !== 6) {
            setError(t`Введіть 6 цифр із застосунку-автентифікатора.`);
            codeInput.current?.focus();
            return;
        }

        onBusy(true);
        try {
            await unwrap(api.POST("/api/v1/auth/step-up", { body: { code: value } }));
            settleStepUp(true);
        } catch (failure) {
            setError(describeError(failure, t`Не вдалося перевірити код. Спробуйте ще раз.`));
            setCode("");
            codeInput.current?.focus();
        } finally {
            onBusy(false);
        }
    }

    /**
     * Confirms with a passkey of this device.
     */
    async function confirmWithPasskey(): Promise<void> {
        onBusy(true);
        try {
            const { options } = await unwrap(api.POST("/api/v1/auth/step-up/passkey/options"));
            await unwrap(api.POST("/api/v1/auth/step-up/passkey", { body: { credential: await askForPasskey(options) } }));
            settleStepUp(true);
        } catch (failure) {
            if (passkeyRefusal(failure)) {
                toast(t`Ключ доступу не використано. Спробуйте ще раз або введіть код із застосунку.`, { tone: "warning" });
            } else {
                toast(describeError(failure, t`Не вдалося підтвердити ключем доступу. Введіть код із застосунку.`), { tone: "error" });
            }
        } finally {
            onBusy(false);
        }
    }

    return (
        <form
            className={layout.stack}
            noValidate
            onSubmit={(event) => {
                event.preventDefault();
                void confirmWithCode(code);
            }}
        >
            <Field label={t`Код із застосунку-автентифікатора`} error={error}>
                {(ids) => (
                    <OtpInput
                        {...ids}
                        ref={codeInput}
                        value={code}
                        onChange={(value) => {
                            // Not disabled while a code is checked: the field would lose the focus the next one needs.
                            if (!busy) {
                                setCode(value);
                                setError(undefined);
                            }
                        }}
                        onComplete={(value) => void confirmWithCode(value)}
                        data-initial-focus
                    />
                )}
            </Field>
            {passkeys.data && passkeys.data.length > 0 && (
                <Button variant="secondary" block icon={Fingerprint} disabled={busy} onClick={() => void confirmWithPasskey()}>
                    {t`Підтвердити ключем доступу`}
                </Button>
            )}
            <DialogActions>
                <Button variant="secondary" disabled={busy} onClick={() => settleStepUp(false)}>
                    {t`Скасувати`}
                </Button>
                <Button type="submit" icon={ShieldCheck} busy={busy}>
                    {t`Підтвердити й продовжити`}
                </Button>
            </DialogActions>
        </form>
    );
}
