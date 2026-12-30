import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { PlugZap, Save } from "lucide-react";
import { useState } from "react";
import { Controller, useForm } from "react-hook-form";
import { z } from "zod";
import { describeError } from "@/shared/api/problem";
import type { SignInProviderDto } from "@/shared/api/schema";
import { useEditedRecord, useTouched } from "@/shared/lib/editedRecord";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Checkbox } from "@/shared/ui/Checkbox";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { EditedRecord, readAgain, StaleRecord } from "@/shared/ui/EditedRecord";
import { Field } from "@/shared/ui/Field";
import { PasswordInput } from "@/shared/ui/PasswordInput";
import { Select } from "@/shared/ui/Select";
import { Textarea } from "@/shared/ui/Textarea";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { signInProvidersApi, signInProvidersQuery } from "@/features/admin/api/signInProvidersApi";
import { directoryAddress, hostChoices, readDirectoryAddress } from "@/features/admin/lib/signInDirectory";
import { maxDomains, splitDomains } from "@/features/admin/lib/signInProvider";

/** The longest name of a provider (matches IdentityProvider.NameMaxLength). */
const maxNameLength = 64;

/** The longest name of a service account (matches IdentityProvider.ClientIdMaxLength). */
const maxBindDnLength = 256;

/** The longest password of a service account (matches IdentityProvider.ClientSecretMaxLength). */
const maxPasswordLength = 512;

/** The longest base entry (matches DirectorySettings.BaseDnMaxLength). */
const maxBaseDnLength = 512;

/**
 * Props of {@link SignInDirectoryDialog}.
 */
export interface SignInDirectoryDialogProps {
    /** The directory being changed, "new" for a new one, or null while the dialog is closed. */
    readonly directory: SignInProviderDto | "new" | null;
    /** The hosts the operator allows. */
    readonly hosts: readonly string[];
    /** Called when the form is done with. */
    readonly onClose: () => void;
}

/**
 * The dialog of a new or changed directory people sign in with.
 * @param props The props.
 * @returns The dialog.
 */
export function SignInDirectoryDialog({ directory, hosts, onClose }: SignInDirectoryDialogProps) {
    const { t } = useLingui();
    const { refetch } = useQuery(signInProvidersQuery);
    const existing = directory === "new" ? null : directory;
    return (
        <Dialog
            open={directory !== null}
            onClose={onClose}
            title={directory === "new" ? t`Новий каталог` : t`Змінити каталог`}
            description={t`Люди вводять на сторінці входу пароль свого каталогу. Код автентифікатора потрібен, як і раніше.`}
        >
            {directory !== null && (
                <EditedRecord
                    key={existing?.id ?? "new"}
                    latest={existing}
                    reload={() => readAgain(refetch, ({ items }) => items.find(({ id }) => id === existing?.id))}
                >
                    {(record) => <DirectoryForm existing={record} hosts={hosts} onClose={onClose} />}
                </EditedRecord>
            )}
        </Dialog>
    );
}

/**
 * Props of {@link DirectoryForm}.
 */
interface DirectoryFormProps {
    /** The directory being changed (null for a new one). */
    readonly existing: SignInProviderDto | null;
    /** The hosts the operator allows. */
    readonly hosts: readonly string[];
    /** Called when the form is done with. */
    readonly onClose: () => void;
}

/**
 * The form of a directory. The password is only written: an empty field keeps the saved one, unless the server or the service
 * account is another one now.
 * @param props The props.
 * @returns The form.
 */
function DirectoryForm({ existing, hosts, onClose }: DirectoryFormProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const edited = useEditedRecord();
    const [checking, setChecking] = useState(false);
    const saved = existing ? readDirectoryAddress(existing.issuer) : null;
    const schema = z
        .object({
            name: z
                .string()
                .trim()
                .min(1, t`Вкажіть назву.`)
                .max(maxNameLength),
            host: z.string().min(1, t`Оберіть сервер.`),
            tls: z.enum(["ldaps", "starttls"]),
            bindDn: z
                .string()
                .trim()
                .min(1, t`Вкажіть службовий обліковий запис.`)
                .max(maxBindDnLength),
            password: z.string().max(maxPasswordLength),
            baseDn: z
                .string()
                .trim()
                .min(1, t`Вкажіть, де шукати людей.`)
                .max(maxBaseDnLength),
            mailAttribute: z.enum(["Mail", "UserPrincipalName"]),
            domains: z.string().refine(
                (value) => {
                    const count = splitDomains(value).length;
                    return count > 0 && count <= maxDomains;
                },
                { error: t`Вкажіть від 1 до ${maxDomains} доменів, наприклад company.ua.` },
            ),
            isEnabled: z.boolean(),
        })
        .refine(
            (values) =>
                values.password !== "" ||
                (existing !== null && directoryAddress(values.host, values.tls) === existing.issuer && values.bindDn === existing.clientId),
            {
                path: ["password"],
                error: existing
                    ? t`Сервер або обліковий запис змінено, тому введіть пароль ще раз.`
                    : t`Вкажіть пароль службового облікового запису.`,
            },
        );
    const { register, control, handleSubmit, trigger, getValues, formState } = useForm({
        resolver: zodResolver(schema),
        mode: "onTouched",
        defaultValues: {
            name: existing?.name ?? "",
            host: saved?.host ?? (hosts.length === 1 ? (hosts[0] ?? "") : ""),
            tls: saved?.tls ?? "ldaps",
            bindDn: existing?.clientId ?? "",
            password: "",
            baseDn: existing?.baseDn ?? "",
            mailAttribute: existing?.mailAttribute ?? "Mail",
            domains: (existing?.domains ?? []).join("\n"),
            isEnabled: existing?.isEnabled ?? true,
        },
    });
    const { errors, isDirty, isSubmitting } = formState;
    useTouched(() => isDirty);

    /**
     * Asks the server to connect with what is typed; nothing is saved.
     */
    async function check(): Promise<void> {
        if (!(await trigger(["host", "tls", "bindDn", "password", "baseDn"], { shouldFocus: true }))) {
            return;
        }

        const values = getValues();
        setChecking(true);
        try {
            await signInProvidersApi.checkDirectory({
                providerId: existing?.id ?? null,
                address: directoryAddress(values.host, values.tls),
                bindDn: values.bindDn.trim(),
                password: values.password === "" ? null : values.password,
                baseDn: values.baseDn.trim(),
                mailAttribute: values.mailAttribute,
            });
            toast(t`З'єднання працює: каталог прийняв службовий обліковий запис`);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося перевірити з'єднання. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setChecking(false);
        }
    }

    /**
     * Saves the directory.
     * @param values The form values.
     */
    async function save(values: z.infer<typeof schema>): Promise<void> {
        const body = {
            kind: "Directory" as const,
            name: values.name,
            issuer: directoryAddress(values.host, values.tls),
            clientId: values.bindDn,
            clientSecret: values.password === "" ? null : values.password,
            domains: splitDomains(values.domains),
            isEnabled: values.isEnabled,
            baseDn: values.baseDn,
            mailAttribute: values.mailAttribute,
        };
        try {
            if (existing) {
                await signInProvidersApi.update(existing.id, { ...body, revision: existing.revision });
            } else {
                await signInProvidersApi.create(body);
            }

            toast(t`Каталог збережено`);
            onClose();
            await queryClient.invalidateQueries({ queryKey: signInProvidersQuery.queryKey });
        } catch (failure) {
            if (edited?.refused(failure)) {
                return;
            }

            toast(describeError(failure, t`Не вдалося зберегти каталог. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    return (
        <form className={layout.stackLg} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
            <StaleRecord title={t`Каталог змінено в іншому місці`} />
            <Field label={t`Назва`} hint={t`Її бачать люди в профілі та адміністратори.`} error={errors.name?.message} required>
                {(ids) => <TextInput {...ids} {...register("name")} maxLength={maxNameLength} autoComplete="off" data-initial-focus />}
            </Field>
            <Controller
                control={control}
                name="host"
                render={({ field }) => (
                    <Field
                        label={t`Сервер каталогу`}
                        hint={t`Список дозволених серверів веде оператор кабінету.`}
                        error={errors.host?.message}
                        required
                    >
                        {(ids) => (
                            <Select
                                {...ids}
                                ref={field.ref}
                                value={field.value}
                                onChange={field.onChange}
                                onBlur={field.onBlur}
                                placeholder={t`Оберіть сервер`}
                                options={hostChoices(hosts, saved?.host).map((host) => ({ value: host, label: host }))}
                            />
                        )}
                    </Field>
                )}
            />
            <Controller
                control={control}
                name="tls"
                render={({ field }) => (
                    <Field label={t`Захист з'єднання`} hint={t`Без TLS кабінет не під'єднується.`}>
                        {(ids) => (
                            <Select
                                {...ids}
                                ref={field.ref}
                                value={field.value}
                                onChange={field.onChange}
                                onBlur={field.onBlur}
                                options={[
                                    { value: "ldaps", label: t`LDAPS, порт 636` },
                                    { value: "starttls", label: t`StartTLS, порт 389` },
                                ]}
                            />
                        )}
                    </Field>
                )}
            />
            <Field
                label={t`Службовий обліковий запис (DN)`}
                hint={t`Кабінет шукає ним людей. Досить права на читання.`}
                error={errors.bindDn?.message}
                required
            >
                {(ids) => (
                    <TextInput
                        {...ids}
                        {...register("bindDn")}
                        maxLength={maxBindDnLength}
                        placeholder="CN=odc,DC=company,DC=ua"
                        autoComplete="off"
                        spellCheck={false}
                    />
                )}
            </Field>
            <Field
                label={t`Пароль службового облікового запису`}
                hint={existing ? t`Збережений пароль не показується. Залиште поле порожнім, щоб його не змінювати.` : undefined}
                error={errors.password?.message}
                required={existing === null}
            >
                {(ids) => <PasswordInput {...ids} {...register("password")} maxLength={maxPasswordLength} autoComplete="new-password" />}
            </Field>
            <Field
                label={t`Де шукати людей (базовий DN)`}
                hint={t`Кабінет шукає в цьому записі й в усьому, що під ним.`}
                error={errors.baseDn?.message}
                required
            >
                {(ids) => (
                    <TextInput
                        {...ids}
                        {...register("baseDn")}
                        maxLength={maxBaseDnLength}
                        placeholder="OU=People,DC=org,DC=ua"
                        autoComplete="off"
                        spellCheck={false}
                    />
                )}
            </Field>
            <Controller
                control={control}
                name="mailAttribute"
                render={({ field }) => (
                    <Field
                        label={t`Атрибут з електронною поштою`}
                        hint={t`Люди не повинні мати змоги самі змінювати його в каталозі.`}
                        error={errors.mailAttribute?.message}
                    >
                        {(ids) => (
                            <Select
                                {...ids}
                                ref={field.ref}
                                value={field.value}
                                onChange={field.onChange}
                                onBlur={field.onBlur}
                                options={[
                                    { value: "Mail", label: "mail" },
                                    { value: "UserPrincipalName", label: "userPrincipalName" },
                                ]}
                            />
                        )}
                    </Field>
                )}
            />
            <Field
                label={t`Домени електронної пошти`}
                hint={t`Кожен з нового рядка. Люди з адресами в цих доменах входитимуть лише з паролем каталогу.`}
                error={errors.domains?.message}
                required
            >
                {(ids) => <Textarea {...ids} {...register("domains")} rows={3} placeholder="company.ua" spellCheck={false} />}
            </Field>
            <Checkbox {...register("isEnabled")} hint={t`Якщо вимкнути, люди знову входитимуть із паролем КОД.`}>
                {t`Увімкнено`}
            </Checkbox>
            <DialogActions>
                <Button variant="secondary" onClick={onClose} disabled={isSubmitting}>
                    {t`Скасувати`}
                </Button>
                <Button variant="secondary" icon={PlugZap} busy={checking} disabled={isSubmitting} onClick={() => void check()}>
                    {t`Перевірити з'єднання`}
                </Button>
                <Button type="submit" icon={Save} busy={isSubmitting} disabled={checking}>
                    {existing ? t`Зберегти` : t`Додати каталог`}
                </Button>
            </DialogActions>
        </form>
    );
}
