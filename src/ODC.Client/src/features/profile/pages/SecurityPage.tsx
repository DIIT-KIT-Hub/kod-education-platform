import { Plural, useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { LogOut, RefreshCw } from "lucide-react";
import { useRef, useState } from "react";
import { useNavigate } from "react-router";
import { describeError } from "@/shared/api/problem";
import type { ProfileDto } from "@/shared/api/schema";
import { formatDateTime } from "@/shared/i18n/format";
import { profileKeys, profileQuery } from "@/shared/session/profile";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { Field } from "@/shared/ui/Field";
import { OtpInput } from "@/shared/ui/OtpInput";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { profileApi, sessionsQuery } from "@/features/profile/api/profileApi";
import { ActiveSessionsCard } from "@/features/profile/components/ActiveSessionsCard";
import { AuthenticatorCard } from "@/features/profile/components/AuthenticatorCard";
import { PasskeysCard } from "@/features/profile/components/PasskeysCard";
import { PasswordCard } from "@/features/profile/components/PasswordCard";
import { ProfileTabs } from "@/features/profile/components/ProfileTabs";
import { SignInLinksCard } from "@/features/profile/components/SignInLinksCard";
import { protectedUntil } from "@/features/profile/lib/freshSession";
import { keepNewRecoveryCodes, newRecoveryCodesPath } from "@/features/profile/lib/newRecoveryCodes";
import styles from "./profile.module.css";

/**
 * Security settings: password, two-factor authentication, passkeys, recovery codes, the active sign-ins and the way out of all
 * the other ones.
 * @returns The page.
 */
export function SecurityPage() {
    const { t } = useLingui();
    const navigate = useNavigate();
    const profile = useQuery(profileQuery);

    /**
     * Shows recovery codes made by either card on a page of their own. Here a sign-out or another person's sign-in in
     * another tab would load the application anew and take away codes the server answers only once (review R6-C05).
     * @param codes The new codes.
     */
    function showCodes(codes: readonly string[]): void {
        keepNewRecoveryCodes(codes);
        void navigate(newRecoveryCodesPath);
    }

    return (
        <>
            <PageHeader title={t`Безпека`} subtitle={t`Пароль, способи входу та інші пристрої.`} />
            <ProfileTabs current="security" />
            {profile.isPending && <SkeletonPage header={false} />}
            {profile.data && (
                <div className={[styles.security, layout.stagger].join(" ")}>
                    <PasswordCard />

                    <AuthenticatorCard twoFactorEnabled={profile.data.twoFactorEnabled} onReplaced={showCodes} />
                    <PasskeysCard twoFactorEnabled={profile.data.twoFactorEnabled} />
                    <SignInLinksCard />
                    <RecoveryCodes profile={profile.data} onCreated={showCodes} />
                    <OtherDevices />
                    <ActiveSessionsCard />
                </div>
            )}
        </>
    );
}

/**
 * Props of {@link RecoveryCodes}.
 */
interface RecoveryCodesProps {
    /** The profile. */
    readonly profile: ProfileDto;
    /** Called with a new set, which is shown once on a page of its own. */
    readonly onCreated: (codes: readonly string[]) => void;
}

/**
 * The number of unused recovery codes and a button that opens the form of a new set: it is created after the authenticator
 * code is confirmed (a valid session alone is not enough to replace them), and the form closes.
 * @param props The props.
 * @returns The card.
 */
function RecoveryCodes({ profile, onCreated }: RecoveryCodesProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [code, setCode] = useState("");
    // "cancelled": the button that opened the form takes the focus back (after a success the page of the new codes opens).
    const [form, setForm] = useState<"closed" | "open" | "cancelled">("closed");
    const [error, setError] = useState<string>();
    const [busy, setBusy] = useState(false);
    const codeInput = useRef<HTMLInputElement>(null);

    /**
     * Replaces the recovery codes after a confirmation.
     */
    async function regenerate(): Promise<void> {
        if (code.length !== 6) {
            setError(t`Введіть 6 цифр із застосунку-автентифікатора.`);
            codeInput.current?.focus();
            return;
        }

        if (!(await confirm({ title: t`Створити нові коди?`, text: t`Старі перестануть діяти.`, confirmText: t`Створити коди` }))) {
            return;
        }

        setBusy(true);
        try {
            const result = await profileApi.recoveryCodes(code);
            onCreated(result.codes);
            setForm("closed");
            await queryClient.invalidateQueries({ queryKey: profileKeys.all });
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося створити коди. Спробуйте ще раз.`), { tone: "error" });
            codeInput.current?.focus();
        } finally {
            setCode("");
            setBusy(false);
        }
    }

    return (
        <Card title={t`Резервні коди`} subtitle={t`Для входу без телефону. Кожен код діє один раз.`}>
            <p className={styles.counter}>
                <span className={styles.counterValue}>{profile.recoveryCodesLeft}</span>
                <span className={layout.muted}>
                    <Plural
                        value={profile.recoveryCodesLeft}
                        one="код залишився"
                        few="коди залишилися"
                        many="кодів залишилося"
                        other="коду залишилося"
                    />
                </span>
            </p>
            {profile.twoFactorEnabled && form !== "open" && (
                <div>
                    <Button variant="secondary" icon={RefreshCw} autoFocus={form === "cancelled"} onClick={() => setForm("open")}>
                        {t`Створити нові коди`}
                    </Button>
                </div>
            )}
            {profile.twoFactorEnabled && form === "open" && (
                <form
                    className={styles.stepUp}
                    noValidate
                    onSubmit={(event) => {
                        event.preventDefault();
                        void regenerate();
                    }}
                >
                    <p
                        className={[layout.textSm, layout.muted].join(" ")}
                    >{t`Щоб створити нові коди, введіть код із застосунку. Попередні коди перестануть діяти.`}</p>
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
                                autoFocus
                            />
                        )}
                    </Field>
                    <div className={layout.cluster}>
                        <Button type="submit" variant="secondary" icon={RefreshCw} busy={busy}>
                            {t`Створити нові коди`}
                        </Button>
                        <Button
                            variant="ghost"
                            disabled={busy}
                            onClick={() => {
                                setCode("");
                                setError(undefined);
                                setForm("cancelled");
                            }}
                        >
                            {t`Скасувати`}
                        </Button>
                    </div>
                </form>
            )}
        </Card>
    );
}

/**
 * Ends the sign-ins on every other device; this browser gets new tokens.
 * @returns The card.
 */
function OtherDevices() {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [busy, setBusy] = useState(false);
    const sessions = useQuery({ ...sessionsQuery, meta: { loadErrors: "quiet" } });
    const until = protectedUntil(sessions.data);
    const moment = until ? formatDateTime(until) : "";

    /**
     * Signs out elsewhere after a confirmation.
     */
    async function signOutEverywhere(): Promise<void> {
        if (!(await confirm({ title: t`Вийти на всіх інших пристроях?`, confirmText: t`Вийти на інших пристроях` }))) {
            return;
        }

        setBusy(true);
        try {
            await profileApi.signOutEverywhere();
            toast(t`Сеанси на інших пристроях завершено`);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося виконати дію. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setBusy(false);
            await queryClient.invalidateQueries({ queryKey: sessionsQuery.queryKey });
        }
    }

    return (
        <Card
            title={t`Інші пристрої`}
            subtitle={t`Не вийшли з кабінету на чужому комп'ютері або загубили телефон? Вийдіть усюди, крім цього браузера.`}
        >
            <p className={[layout.textSm, layout.muted].join(" ")}>
                {until
                    ? t`Це новий для Вас браузер, тому вийти звідси на давніших пристроях можна буде після ${moment}.`
                    : t`Інші пристрої втратять доступ за кілька секунд.`}
            </p>
            <div>
                <Button variant="secondary" icon={LogOut} busy={busy} disabled={until !== null} onClick={() => void signOutEverywhere()}>
                    {t`Вийти на інших пристроях`}
                </Button>
            </div>
        </Card>
    );
}
