import { Plural, useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { KeyRound, LogOut, RefreshCw } from "lucide-react";
import { useRef, useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { ProfileDto } from "@/shared/api/schema";
import { useReveal } from "@/shared/lib/reveal";
import { profileKeys, profileQuery } from "@/shared/session/profile";
import layout from "@/shared/styles/layout.module.css";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { CopyButton } from "@/shared/ui/CopyButton";
import { Field } from "@/shared/ui/Field";
import { OtpInput } from "@/shared/ui/OtpInput";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { profileApi, sessionsQuery } from "@/features/profile/api/profileApi";
import { ActiveSessionsCard } from "@/features/profile/components/ActiveSessionsCard";
import { AuthenticatorCard } from "@/features/profile/components/AuthenticatorCard";
import { PasskeysCard } from "@/features/profile/components/PasskeysCard";
import { ProfileTabs } from "@/features/profile/components/ProfileTabs";
import { SignInLinksCard } from "@/features/profile/components/SignInLinksCard";
import styles from "./profile.module.css";

/**
 * Security settings: password, two-factor authentication, passkeys, recovery codes, the active sign-ins and the way out of all
 * the other ones.
 * @returns The page.
 */
export function SecurityPage() {
    const { t } = useLingui();
    const profile = useQuery(profileQuery);
    // The recovery codes made last, by either card: a set of codes shown on the page is always the one in force.
    const [codes, setCodes] = useState<readonly string[] | null>(null);

    return (
        <>
            <PageHeader title={t`Безпека`} subtitle={t`Пароль, способи входу та інші пристрої.`} />
            <ProfileTabs current="security" />
            {profile.isPending && <SkeletonPage header={false} />}
            {profile.data && (
                <div className={[styles.security, layout.stagger].join(" ")}>
                    <Card
                        title={t`Пароль`}
                        subtitle={t`Не використовуйте його в інших сервісах. Змініть пароль, якщо його міг дізнатися хтось інший.`}
                    >
                        <div>
                            <ButtonLink to="/account/change-password" icon={KeyRound}>
                                {t`Змінити пароль`}
                            </ButtonLink>
                        </div>
                    </Card>

                    <AuthenticatorCard twoFactorEnabled={profile.data.twoFactorEnabled} onReplaced={setCodes} />
                    <PasskeysCard twoFactorEnabled={profile.data.twoFactorEnabled} />
                    <SignInLinksCard />
                    <RecoveryCodes profile={profile.data} codes={codes} onCreated={setCodes} />
                    <ActiveSessionsCard />
                    <OtherDevices />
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
    /** The codes made last on this page (null: none). */
    readonly codes: readonly string[] | null;
    /** Called with a new set. */
    readonly onCreated: (codes: readonly string[]) => void;
}

/**
 * The number of unused recovery codes and a button that opens the form of a new set: it is created after the authenticator
 * code is confirmed (a valid session alone is not enough to replace them), and the form closes.
 * @param props The props.
 * @returns The card.
 */
function RecoveryCodes({ profile, codes, onCreated }: RecoveryCodesProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [code, setCode] = useState("");
    // The new codes are shown once, above the button that asks for the next ones.
    const secret = useReveal(codes);
    // "cancelled": the button that opened the form takes the focus back (after a success the new codes come into view).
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
            {codes && (
                <div ref={secret} className={styles.secret}>
                    <span className={layout.strong}>{t`Збережіть нові коди зараз: вдруге їх не буде показано.`}</span>
                    <ul className={styles.codes}>
                        {codes.map((item) => (
                            <li key={item}>{item}</li>
                        ))}
                    </ul>
                    <div>
                        <CopyButton value={codes.join("\n")} size="sm">
                            {t`Скопіювати`}
                        </CopyButton>
                    </div>
                </div>
            )}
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
            toast(t`Входи на інших пристроях завершено`);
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
            <p className={[layout.textSm, layout.muted].join(" ")}>{t`Інші пристрої втратять доступ за кілька секунд.`}</p>
            <div>
                <Button variant="secondary" icon={LogOut} busy={busy} onClick={() => void signOutEverywhere()}>
                    {t`Вийти на інших пристроях`}
                </Button>
            </div>
        </Card>
    );
}
