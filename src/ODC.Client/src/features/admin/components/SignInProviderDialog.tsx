import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Save } from "lucide-react";
import { useState } from "react";
import { useForm } from "react-hook-form";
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
import { Textarea } from "@/shared/ui/Textarea";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { signInProvidersApi, signInProvidersQuery } from "@/features/admin/api/signInProvidersApi";
import { isIssuer, maxDomains, splitDomains } from "@/features/admin/lib/signInProvider";

/** The longest name of a provider (matches IdentityProvider.NameMaxLength). */
const maxNameLength = 64;

/** The longest address of a provider (matches ProviderAddress.MaxLength). */
const maxIssuerLength = 500;

/** The longest client identifier (matches IdentityProvider.ClientIdMaxLength). */
const maxClientIdLength = 256;

/** The longest client secret (matches IdentityProvider.ClientSecretMaxLength). */
const maxSecretLength = 512;

/**
 * Props of {@link SignInProviderDialog}.
 */
export interface SignInProviderDialogProps {
    /** The provider being changed, "new" for a new one, or null while the dialog is closed. */
    readonly provider: SignInProviderDto | "new" | null;
    /** Called when the form is done with. */
    readonly onClose: () => void;
}

/**
 * The dialog of a new or changed sign-in provider.
 * @param props The props.
 * @returns The dialog.
 */
export function SignInProviderDialog({ provider, onClose }: SignInProviderDialogProps) {
    const { t } = useLingui();
    // An answer under way must still find its form, so the dialog closes only after it.
    const [saving, setSaving] = useState(false);
    const { refetch } = useQuery(signInProvidersQuery);
    const existing = provider === "new" ? null : provider;
    return (
        <Dialog
            open={provider !== null}
            locked={saving}
            onClose={onClose}
            title={provider === "new" ? t`Новий провайдер входу` : t`Змінити провайдера входу`}
        >
            {provider !== null && (
                <EditedRecord
                    key={existing?.id ?? "new"}
                    latest={existing}
                    reload={() => readAgain(refetch, ({ items }) => items.find(({ id }) => id === existing?.id))}
                >
                    {(record) => <ProviderForm existing={record} onClose={onClose} onSaving={setSaving} />}
                </EditedRecord>
            )}
        </Dialog>
    );
}

/**
 * Props of {@link ProviderForm}.
 */
interface ProviderFormProps {
    /** The provider being changed, or null for a new one. */
    readonly existing: SignInProviderDto | null;
    /** Called when the form is done with. */
    readonly onClose: () => void;
    /** Called when a request begins (true) and once it is answered (false). */
    readonly onSaving: (isSaving: boolean) => void;
}

/**
 * The form of a provider. The secret is only written: an empty field keeps the saved one, unless the provider or the client
 * is another one now.
 * @param props The provider being changed (null for a new one) and what to call at the end.
 * @returns The form.
 */
function ProviderForm({ existing, onClose, onSaving }: ProviderFormProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const edited = useEditedRecord();
    const schema = z
        .object({
            name: z
                .string()
                .trim()
                .min(1, t`Вкажіть назву.`)
                .max(maxNameLength),
            issuer: z
                .string()
                .trim()
                .refine(isIssuer, {
                    error: t`Вкажіть адресу, що починається з https:// і містить доменне ім'я, без параметрів.`,
                }),
            clientId: z
                .string()
                .trim()
                .min(1, t`Вкажіть ідентифікатор клієнта.`)
                .max(maxClientIdLength),
            clientSecret: z.string().max(maxSecretLength),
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
                values.clientSecret !== "" ||
                (existing !== null && values.issuer === existing.issuer && values.clientId === existing.clientId),
            {
                path: ["clientSecret"],
                error: existing
                    ? t`Адресу або ідентифікатор змінено, тому введіть секрет ще раз.`
                    : t`Вкажіть секрет, який видав провайдер.`,
            },
        );
    const { register, handleSubmit, formState } = useForm({
        resolver: zodResolver(schema),
        mode: "onTouched",
        defaultValues: {
            name: existing?.name ?? "",
            issuer: existing?.issuer ?? "",
            clientId: existing?.clientId ?? "",
            clientSecret: "",
            domains: (existing?.domains ?? []).join("\n"),
            isEnabled: existing?.isEnabled ?? true,
        },
    });
    const { errors, isDirty, isSubmitting } = formState;
    useTouched(() => isDirty);

    /**
     * Saves the provider.
     * @param values The form values.
     */
    async function save(values: z.infer<typeof schema>): Promise<void> {
        const body = {
            ...values,
            clientSecret: values.clientSecret === "" ? null : values.clientSecret,
            domains: splitDomains(values.domains),
        };
        onSaving(true);
        try {
            if (existing) {
                await signInProvidersApi.update(existing.id, { ...body, revision: existing.revision });
            } else {
                await signInProvidersApi.create(body);
            }

            onSaving(false);
            toast(t`Провайдера входу збережено`);
            onClose();
            await queryClient.invalidateQueries({ queryKey: signInProvidersQuery.queryKey });
        } catch (failure) {
            onSaving(false);
            if (edited?.refused(failure)) {
                return;
            }

            toast(describeError(failure, t`Не вдалося зберегти провайдера. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    return (
        <form className={layout.stackLg} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
            <StaleRecord title={t`Провайдера входу змінено в іншому місці`} />
            <Field label={t`Назва`} hint={t`Її видно на кнопці сторінки входу.`} error={errors.name?.message} required>
                {(ids) => <TextInput {...ids} {...register("name")} maxLength={maxNameLength} autoComplete="off" data-initial-focus />}
            </Field>
            <Field
                label={t`Адреса провайдера (issuer)`}
                hint={t`Скопіюйте її з налаштувань провайдера точно, зі скісною рискою в кінці, якщо вона там є.`}
                error={errors.issuer?.message}
                required
            >
                {(ids) => (
                    <TextInput
                        {...ids}
                        {...register("issuer")}
                        type="url"
                        inputMode="url"
                        maxLength={maxIssuerLength}
                        placeholder="https://"
                        autoComplete="off"
                        spellCheck={false}
                    />
                )}
            </Field>
            <Field label={t`Ідентифікатор клієнта`} error={errors.clientId?.message} required>
                {(ids) => (
                    <TextInput {...ids} {...register("clientId")} maxLength={maxClientIdLength} autoComplete="off" spellCheck={false} />
                )}
            </Field>
            <Field
                label={t`Секрет клієнта`}
                hint={existing ? t`Збережений секрет не показується. Залиште поле порожнім, щоб його не змінювати.` : undefined}
                error={errors.clientSecret?.message}
                required={existing === null}
            >
                {(ids) => <PasswordInput {...ids} {...register("clientSecret")} maxLength={maxSecretLength} autoComplete="new-password" />}
            </Field>
            <Field
                label={t`Домени електронної пошти`}
                hint={t`Кожен з нового рядка. Через провайдера увійдуть лише люди з адресами в цих доменах.`}
                error={errors.domains?.message}
                required
            >
                {(ids) => <Textarea {...ids} {...register("domains")} rows={3} placeholder="company.ua" spellCheck={false} />}
            </Field>
            <Checkbox
                {...register("isEnabled")}
                hint={t`Якщо вимкнути, кнопка зникне зі сторінки входу, а зв'язки з обліковими записами лишаться.`}
            >
                {t`Увімкнено`}
            </Checkbox>
            <DialogActions>
                <Button variant="secondary" onClick={onClose} disabled={isSubmitting}>
                    {t`Скасувати`}
                </Button>
                <Button type="submit" icon={Save} busy={isSubmitting}>
                    {existing ? t`Зберегти` : t`Додати провайдера`}
                </Button>
            </DialogActions>
        </form>
    );
}
