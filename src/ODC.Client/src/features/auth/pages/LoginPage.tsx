import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowRight, Fingerprint, UserCheck } from "lucide-react";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { Link, useNavigate } from "react-router";
import { z } from "zod";
import { ApiError, describeError } from "@/shared/api/problem";
import { signingPageInfoQuery } from "@/shared/api/signingPageInfo";
import { canSignInWith } from "@/shared/lib/emailAddress";
import { passkeyRefusal, supportsPasskeys, usePasskey as askForPasskey } from "@/shared/lib/passkeys";
import layout from "@/shared/styles/layout.module.css";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Checkbox } from "@/shared/ui/Checkbox";
import { Field } from "@/shared/ui/Field";
import { PasswordInput } from "@/shared/ui/PasswordInput";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { authApi } from "@/features/auth/api/authApi";
import { AuthHeader } from "@/features/auth/components/AuthHeader";
import { SsoButtons } from "@/features/auth/components/SsoButtons";
import { SsoRefusal } from "@/features/auth/components/SsoRefusal";
import { completeSignIn, flowUrl, forgetSignInSteps, useReturnUrl } from "@/features/auth/lib/flow";
import styles from "./auth.module.css";

/**
 * The first step of signing in: e-mail and password. Then the authenticator code, or the authenticator setup for a
 * new account. A passkey signs in at once, without both; a provider of the person's organization takes the place of the
 * password alone.
 * @returns The page.
 */
export function LoginPage() {
    const { t } = useLingui();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const [askingPasskey, setAskingPasskey] = useState(false);
    const returnUrl = useReturnUrl();
    const info = useQuery(signingPageInfoQuery);

    const schema = z.object({
        email: z
            .string()
            .trim()
            .min(1, t`Вкажіть електронну пошту.`)
            .refine(canSignInWith, t`Вкажіть повну адресу, наприклад name@example.com.`),
        password: z
            .string()
            .min(1, t`Вкажіть пароль.`)
            .max(128, t`Пароль не може бути довшим за 128 символів.`),
        rememberMe: z.boolean(),
    });

    const { register, handleSubmit, getValues, formState } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { email: "", password: "", rememberMe: false },
    });

    /**
     * Checks the password and goes on to the next step.
     * @param values The form values.
     */
    async function signIn(values: z.infer<typeof schema>): Promise<void> {
        try {
            const { next } = await authApi.login(values.email, values.password, values.rememberMe);
            forgetSignInSteps(queryClient);
            await navigate(flowUrl(next === "Setup" ? "/account/setup-authenticator" : "/account/login-2fa", returnUrl, values.rememberMe));
        } catch (failure) {
            if (failure instanceof ApiError && failure.code === "locked_out") {
                await navigate("/account/lockout");
                return;
            }

            toast(describeError(failure, t`Не вдалося зв'язатися з сервером. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    /**
     * Signs in with a passkey of this device: the device checks the person, so neither the password nor the code is asked.
     */
    async function signInWithPasskey(): Promise<void> {
        setAskingPasskey(true);
        try {
            const { options } = await authApi.passkeyOptions();
            await authApi.passkey(await askForPasskey(options), getValues("rememberMe"));
            await completeSignIn(queryClient);
            await navigate(returnUrl, { replace: true });
        } catch (failure) {
            if (passkeyRefusal(failure)) {
                toast(
                    t`Вхід із ключем доступу не завершено. Якщо на цьому пристрої його немає, увійдіть із паролем і додайте ключ у профілі.`,
                    {
                        tone: "warning",
                    },
                );
            } else {
                toast(describeError(failure, t`Не вдалося увійти з ключем доступу. Спробуйте ще раз або увійдіть із паролем.`), {
                    tone: "error",
                });
            }
        } finally {
            setAskingPasskey(false);
        }
    }

    return (
        <>
            <AuthHeader
                title={t`Вхід до кабінету`}
                pageTitle={t`Вхід`}
                text={t`Обліковий запис створює адміністратор Вашої організації.`}
            />

            <SsoRefusal />

            <form className={styles.form} noValidate onSubmit={handleSubmit(signIn)}>
                <Field label={t`Електронна пошта`} error={formState.errors.email?.message}>
                    {(control) => (
                        <TextInput
                            {...control}
                            {...register("email")}
                            type="email"
                            autoComplete="username"
                            inputMode="email"
                            placeholder="name@company.ua"
                            autoFocus
                        />
                    )}
                </Field>
                <Field label={t`Пароль`} error={formState.errors.password?.message}>
                    {(control) => <PasswordInput {...control} {...register("password")} autoComplete="current-password" />}
                </Field>
                <Checkbox {...register("rememberMe")} hint={t`Не використовуйте на спільних комп'ютерах.`}>
                    {t`Запам'ятати мене на цьому пристрої`}
                </Checkbox>
                <Button type="submit" size="lg" block iconEnd={ArrowRight} busy={formState.isSubmitting} disabled={askingPasskey}>
                    {t`Продовжити`}
                </Button>
                {supportsPasskeys() && (
                    <Button
                        variant="secondary"
                        size="lg"
                        block
                        icon={Fingerprint}
                        busy={askingPasskey}
                        disabled={formState.isSubmitting}
                        onClick={() => void signInWithPasskey()}
                    >
                        {t`Увійти з ключем доступу`}
                    </Button>
                )}
                <SsoButtons
                    returnUrl={returnUrl}
                    rememberMe={() => getValues("rememberMe")}
                    disabled={formState.isSubmitting || askingPasskey}
                />
            </form>

            <div className={styles.firstTime}>
                <div>
                    <strong>{t`Вперше в КОД або пароль скинуто?`}</strong>
                    <p>{t`Підтвердьте пошту й задайте пароль.`}</p>
                </div>
                <ButtonLink to="/account/activate" variant="secondary" size="sm" icon={UserCheck}>
                    {t`Активувати`}
                </ButtonLink>
            </div>

            <p className={styles.note}>{t`Забули пароль? Зверніться до адміністратора своєї організації.`}</p>
            <p className={styles.links}>
                {info.data?.publicSigning !== false && (
                    <Link className={[layout.link, styles.ownLine].join(" ")} to="/sign-file">
                        {t`Підписати файл без входу`}
                    </Link>
                )}
                <Link className={[layout.link, styles.ownLine].join(" ")} to="/about-emails">
                    {t`Як упізнати справжній лист кабінету`}
                </Link>
            </p>
        </>
    );
}
