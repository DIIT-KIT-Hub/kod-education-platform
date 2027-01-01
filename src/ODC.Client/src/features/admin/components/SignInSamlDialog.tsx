import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { FileInput, Save } from "lucide-react";
import { useState } from "react";
import { useForm, useWatch } from "react-hook-form";
import { z } from "zod";
import { describeError } from "@/shared/api/problem";
import type { SamlCertificateDto, SignInProviderDto } from "@/shared/api/schema";
import { useEditedRecord, useTouched } from "@/shared/lib/editedRecord";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { Checkbox } from "@/shared/ui/Checkbox";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { EditedRecord, readAgain, StaleRecord } from "@/shared/ui/EditedRecord";
import { Field } from "@/shared/ui/Field";
import { Textarea } from "@/shared/ui/Textarea";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { signInProvidersApi, signInProvidersQuery } from "@/features/admin/api/signInProvidersApi";
import { SamlCertificates } from "@/features/admin/components/SamlCertificates";
import { describedCertificates, isBrowserAddress, maxCertificates, splitCertificates } from "@/features/admin/lib/samlProvider";
import { maxDomains, splitDomains } from "@/features/admin/lib/signInProvider";

/** The longest name of a provider (matches IdentityProvider.NameMaxLength). */
const maxNameLength = 64;

/** The longest entity ID and address (matches ProviderAddress.MaxLength). */
const maxAddressLength = 500;

/** The longest name of an attribute (matches SamlSettings.AttributeMaxLength). */
const maxAttributeLength = 256;

/** The longest metadata document (matches SamlMetadataRequestDto.MetadataMaxLength). */
const maxMetadataLength = 262_144;

/**
 * Props of {@link SignInSamlDialog}.
 */
export interface SignInSamlDialogProps {
    /** The provider being changed, "new" for a new one, or null while the dialog is closed. */
    readonly provider: SignInProviderDto | "new" | null;
    /** Called when the form is done with. */
    readonly onClose: () => void;
}

/**
 * The dialog of a new or changed SAML 2.0 provider.
 * @param props The props.
 * @returns The dialog.
 */
export function SignInSamlDialog({ provider, onClose }: SignInSamlDialogProps) {
    const { t } = useLingui();
    const { refetch } = useQuery(signInProvidersQuery);
    const existing = provider === "new" ? null : provider;
    return (
        <Dialog
            open={provider !== null}
            onClose={onClose}
            title={provider === "new" ? t`Новий провайдер SAML` : t`Змінити провайдера SAML`}
            description={t`Заповніть поля з метаданих провайдера або введіть їх самі.`}
        >
            {provider !== null && (
                <EditedRecord
                    key={existing?.id ?? "new"}
                    latest={existing}
                    reload={() => readAgain(refetch, ({ items }) => items.find(({ id }) => id === existing?.id))}
                >
                    {(record) => <SamlForm existing={record} onClose={onClose} />}
                </EditedRecord>
            )}
        </Dialog>
    );
}

/**
 * Props of {@link SamlForm}.
 */
interface SamlFormProps {
    /** The provider being changed, or null for a new one. */
    readonly existing: SignInProviderDto | null;
    /** Called when the form is done with. */
    readonly onClose: () => void;
}

/**
 * The form of a SAML provider. The metadata only fill the other fields; what is saved is what the fields hold.
 * @param props The provider being changed (null for a new one) and what to call at the end.
 * @returns The form.
 */
function SamlForm({ existing, onClose }: SamlFormProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const edited = useEditedRecord();
    const [reading, setReading] = useState(false);
    const [read, setRead] = useState<readonly SamlCertificateDto[]>([]);
    const [wantsSigned, setWantsSigned] = useState(false);
    const schema = z
        .object({
            metadata: z.string().max(maxMetadataLength),
            metadataAddress: z.string().trim().max(maxAddressLength),
            name: z
                .string()
                .trim()
                .min(1, t`Вкажіть назву.`)
                .max(maxNameLength),
            issuer: z
                .string()
                .trim()
                .min(1, t`Вкажіть ідентифікатор провайдера.`)
                .max(maxAddressLength),
            ssoUrl: z
                .string()
                .trim()
                .refine(isBrowserAddress, { error: t`Вкажіть адресу, що починається з https://.` }),
            certificates: z.string().refine(
                (value) => {
                    const count = splitCertificates(value).length;
                    return count > 0 && count <= maxCertificates;
                },
                { error: t`Вкажіть від 1 до ${maxCertificates} сертифікатів.` },
            ),
            emailAttribute: z.string().trim().max(maxAttributeLength),
            subjectAttribute: z.string().trim().max(maxAttributeLength),
            domains: z.string().refine(
                (value) => {
                    const count = splitDomains(value).length;
                    return count > 0 && count <= maxDomains;
                },
                { error: t`Вкажіть від 1 до ${maxDomains} доменів, наприклад company.ua.` },
            ),
            isEnabled: z.boolean(),
        })
        .refine((values) => values.emailAttribute !== "" || values.subjectAttribute !== "", {
            path: ["emailAttribute"],
            error: t`Вкажіть цей атрибут або атрибут незмінного ідентифікатора.`,
        });
    const { register, control, handleSubmit, getValues, setValue, formState } = useForm({
        resolver: zodResolver(schema),
        mode: "onTouched",
        defaultValues: {
            metadata: "",
            metadataAddress: "",
            name: existing?.name ?? "",
            issuer: existing?.issuer ?? "",
            ssoUrl: existing?.saml?.ssoUrl ?? "",
            certificates: (existing?.saml?.certificates ?? []).map(({ content }) => content).join("\n\n"),
            emailAttribute: existing?.saml?.emailAttribute ?? "",
            subjectAttribute: existing?.saml?.subjectAttribute ?? "",
            domains: (existing?.domains ?? []).join("\n"),
            isEnabled: existing?.isEnabled ?? true,
        },
    });
    const { errors, isDirty, isSubmitting } = formState;
    useTouched(() => isDirty);
    const certificates = describedCertificates(useWatch({ control, name: "certificates" }), [
        ...(existing?.saml?.certificates ?? []),
        ...read,
    ]);

    /**
     * Fills the fields with what the metadata say; nothing is saved.
     */
    async function fill(): Promise<void> {
        const { metadata, metadataAddress } = getValues();
        setReading(true);
        try {
            const settings = await signInProvidersApi.readMetadata({
                metadata: metadata.trim() === "" ? null : metadata,
                address: metadataAddress.trim() === "" ? null : metadataAddress.trim(),
            });
            const change = { shouldDirty: true, shouldValidate: true };
            setValue("issuer", settings.entityId, change);
            setValue("ssoUrl", settings.ssoUrl, change);
            setValue("certificates", settings.certificates.map(({ content }) => content).join("\n\n"), change);
            setRead(settings.certificates);
            setWantsSigned(settings.wantsSignedRequests);
            toast(t`Поля заповнено з метаданих. Звірте відбитки сертифікатів із провайдером`);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося прочитати метадані. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setReading(false);
        }
    }

    /**
     * Saves the provider.
     * @param values The form values.
     */
    async function save(values: z.infer<typeof schema>): Promise<void> {
        const body = {
            kind: "Saml" as const,
            name: values.name,
            issuer: values.issuer,
            clientId: null,
            clientSecret: null,
            domains: splitDomains(values.domains),
            isEnabled: values.isEnabled,
            saml: {
                ssoUrl: values.ssoUrl,
                certificates: splitCertificates(values.certificates),
                subjectAttribute: values.subjectAttribute === "" ? null : values.subjectAttribute,
                emailAttribute: values.emailAttribute === "" ? null : values.emailAttribute,
            },
        };
        try {
            if (existing) {
                await signInProvidersApi.update(existing.id, { ...body, revision: existing.revision });
            } else {
                await signInProvidersApi.create(body);
            }

            toast(t`Провайдера входу збережено`);
            onClose();
            await queryClient.invalidateQueries({ queryKey: signInProvidersQuery.queryKey });
        } catch (failure) {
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
            <Field label={t`Метадані провайдера (XML)`} hint={t`Вставте весь документ або вкажіть нижче його адресу.`}>
                {(ids) => <Textarea {...ids} {...register("metadata")} rows={3} maxLength={maxMetadataLength} spellCheck={false} />}
            </Field>
            <Field label={t`Адреса метаданих`}>
                {(ids) => (
                    <TextInput
                        {...ids}
                        {...register("metadataAddress")}
                        type="url"
                        inputMode="url"
                        maxLength={maxAddressLength}
                        placeholder="https://"
                        autoComplete="off"
                        spellCheck={false}
                    />
                )}
            </Field>
            <div>
                <Button variant="secondary" icon={FileInput} busy={reading} onClick={() => void fill()}>
                    {t`Заповнити з метаданих`}
                </Button>
            </div>
            {wantsSigned && (
                <Alert title={t`Провайдер просить підписані запити`}>
                    {t`КОД надсилає запити без підпису. Вимкніть цю вимогу в провайдера, інакше він відмовить у вході.`}
                </Alert>
            )}
            <Field
                label={t`Ідентифікатор провайдера (entity ID)`}
                hint={t`Скопіюйте його точно, зі скісною рискою в кінці, якщо вона там є.`}
                error={errors.issuer?.message}
                required
            >
                {(ids) => (
                    <TextInput {...ids} {...register("issuer")} maxLength={maxAddressLength} autoComplete="off" spellCheck={false} />
                )}
            </Field>
            <Field label={t`Адреса входу (SSO URL)`} hint={t`Та, що приймає запити HTTP-Redirect.`} error={errors.ssoUrl?.message} required>
                {(ids) => (
                    <TextInput
                        {...ids}
                        {...register("ssoUrl")}
                        type="url"
                        inputMode="url"
                        maxLength={maxAddressLength}
                        placeholder="https://"
                        autoComplete="off"
                        spellCheck={false}
                    />
                )}
            </Field>
            <Field
                label={t`Сертифікати підпису`}
                hint={t`PEM або Base64, між сертифікатами порожній рядок. Перед заміною сертифіката в провайдера додайте сюди новий поруч зі старим.`}
                error={errors.certificates?.message}
                required
            >
                {(ids) => <Textarea {...ids} {...register("certificates")} rows={4} spellCheck={false} />}
            </Field>
            {certificates.length > 0 && <SamlCertificates certificates={certificates} />}
            <Field
                label={t`Атрибут електронної пошти`}
                hint={t`Люди не повинні мати змоги самі змінювати його в провайдера. Порожнє поле: адреса в NameID.`}
                error={errors.emailAttribute?.message}
            >
                {(ids) => (
                    <TextInput
                        {...ids}
                        {...register("emailAttribute")}
                        maxLength={maxAttributeLength}
                        autoComplete="off"
                        spellCheck={false}
                    />
                )}
            </Field>
            <Field
                label={t`Атрибут незмінного ідентифікатора`}
                hint={t`Порожнє поле: постійний (persistent) NameID. Якщо змінити цей атрибут, зв'язки з обліковими записами зникнуть.`}
                error={errors.subjectAttribute?.message}
            >
                {(ids) => (
                    <TextInput
                        {...ids}
                        {...register("subjectAttribute")}
                        maxLength={maxAttributeLength}
                        autoComplete="off"
                        spellCheck={false}
                    />
                )}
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
                    {existing ? t`Зберегти` : t`Додати провайдера SAML`}
                </Button>
            </DialogActions>
        </form>
    );
}
