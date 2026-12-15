import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { ArrowRight, UserCheck } from "lucide-react";
import { useForm } from "react-hook-form";
import { useNavigate } from "react-router";
import { z } from "zod";
import { ApiError, describeError } from "@/shared/api/problem";
import { canSignInWith } from "@/shared/lib/emailAddress";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Checkbox } from "@/shared/ui/Checkbox";
import { Field } from "@/shared/ui/Field";
import { PasswordInput } from "@/shared/ui/PasswordInput";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { authApi } from "@/features/auth/api/authApi";
import { AuthHeader } from "@/features/auth/components/AuthHeader";
import { flowUrl, useReturnUrl } from "@/features/auth/lib/flow";
import styles from "./auth.module.css";

/**
 * The first step of signing in: e-mail and password. Then the authenticator code, or the authenticator setup for a
 * new account.
 * @returns The page.
 */
export function LoginPage() {
    const { t } = useLingui();
    const navigate = useNavigate();
    const returnUrl = useReturnUrl();

    const schema = z.object({
        email: z
            .string()
            .trim()
            .min(1, t`Вкажіть електронну пошту.`)
            .refine(canSignInWith, t`Некоректна адреса електронної пошти.`),
        password: z
            .string()
            .min(1, t`Вкажіть пароль.`)
            .max(128, t`Пароль не може бути довшим за 128 символів.`),
        rememberMe: z.boolean(),
    });

    const { register, handleSubmit, formState } = useForm({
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
            await navigate(flowUrl(next === "setup" ? "/account/setup-authenticator" : "/account/login-2fa", returnUrl, values.rememberMe));
        } catch (failure) {
            if (failure instanceof ApiError && failure.code === "locked_out") {
                await navigate("/account/lockout");
                return;
            }

            toast(describeError(failure, t`Не вдалося зв'язатися з сервером. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    return (
        <>
            <AuthHeader title={t`Вхід до кабінету`} pageTitle={t`Вхід`} text={t`Обліковий запис видає адміністратор Вашої організації.`} />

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
                <Button type="submit" size="lg" block iconEnd={ArrowRight} busy={formState.isSubmitting}>
                    {t`Продовжити`}
                </Button>
            </form>

            <div className={styles.firstTime}>
                <div>
                    <strong>{t`Вперше в КОД?`}</strong>
                    <p>{t`Або пароль скинуто? Підтвердьте пошту кодом і задайте новий.`}</p>
                </div>
                <ButtonLink to="/account/activate" variant="secondary" size="sm" icon={UserCheck}>
                    {t`Активувати`}
                </ButtonLink>
            </div>

            <p className={styles.note}>{t`Забули пароль? Попросіть адміністратора скинути його.`}</p>
        </>
    );
}
