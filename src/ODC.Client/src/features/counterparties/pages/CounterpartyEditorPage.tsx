import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Save } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { Controller, useForm, useWatch } from "react-hook-form";
import { useNavigate, useParams } from "react-router";
import { z } from "zod";
import { ApiError, describeError } from "@/shared/api/problem";
import type { CounterpartyDetailsDto } from "@/shared/api/schema";
import { counterpartyKindNames } from "@/shared/i18n/display";
import { EditedRecord, readAgain, StaleRecord } from "@/shared/ui/EditedRecord";
import { useEditedRecord } from "@/shared/lib/editedRecord";
import { useUnsavedChanges } from "@/shared/lib/unsavedChanges";
import layout from "@/shared/styles/layout.module.css";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { Field } from "@/shared/ui/Field";
import { PageHeader } from "@/shared/ui/PageHeader";
import { Select } from "@/shared/ui/Select";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { Textarea } from "@/shared/ui/Textarea";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { counterpartiesApi, counterpartyQuery, refreshCounterparties } from "@/features/counterparties/api/counterpartiesApi";
import { ContactsField } from "@/features/counterparties/components/ContactsField";
import { CounterpartyMissing } from "@/features/counterparties/components/CounterpartyMissing";
import {
    codeProblem,
    contactDraftsOf,
    contactProblems,
    contactsOf,
    counterpartyKinds,
    type ContactDraft,
} from "@/features/counterparties/lib/counterparties";
import styles from "./counterparties.module.css";

/**
 * Adds or changes a counterparty.
 * @returns The page.
 */
export function CounterpartyEditorPage() {
    const { id } = useParams();
    const counterparty = useQuery({ ...counterpartyQuery(id ?? ""), enabled: id !== undefined });
    if (id === undefined) {
        return <CounterpartyForm key="new" existing={null} />;
    }

    if (counterparty.isPending) {
        return <SkeletonPage variant="form" />;
    }

    // A failed refresh in the background keeps the form with what was typed.
    if (!counterparty.data) {
        return <CounterpartyMissing error={counterparty.error} />;
    }

    return (
        <EditedRecord key={id} latest={counterparty.data} reload={() => readAgain(counterparty.refetch, (found) => found)}>
            {(found) => <CounterpartyForm existing={found} />}
        </EditedRecord>
    );
}

/**
 * The form of a counterparty.
 * @param props The counterparty being changed, or null for a new one.
 * @returns The form.
 */
function CounterpartyForm({ existing }: { readonly existing: CounterpartyDetailsDto | null }) {
    const { t } = useLingui();
    const edited = useEditedRecord();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const form = useRef<HTMLFormElement>(null);
    const leaving = useRef(false);
    const [checked, setChecked] = useState(false);
    const [refusals, setRefusals] = useState(0);
    const [start] = useState(() => contactDraftsOf(existing?.contacts ?? []));
    const [contacts, setContacts] = useState<readonly ContactDraft[]>(start);

    const schema = z
        .object({
            kind: z.enum(["LegalEntity", "Entrepreneur", "Individual"]),
            name: z
                .string()
                .trim()
                .min(1, t`Вкажіть назву.`)
                .max(300),
            shortName: z.string().trim().max(100),
            code: z.string().trim().max(16),
            address: z.string().trim().max(500),
            note: z.string().trim().max(1000),
        })
        .superRefine((values, context) => {
            const problem = codeProblem(values.kind, values.code);
            if (problem) {
                context.addIssue({ code: "custom", path: ["code"], message: t(problem) });
            }
        });

    const { register, control, handleSubmit, formState, setError } = useForm({
        resolver: zodResolver(schema),
        defaultValues: {
            kind: existing?.kind ?? "LegalEntity",
            name: existing?.name ?? "",
            shortName: existing?.shortName ?? "",
            code: existing?.code ?? "",
            address: existing?.address ?? "",
            note: existing?.note ?? "",
        },
    });
    const kind = useWatch({ control, name: "kind" });

    // A refused save takes the focus to the first wrong field of a contact, once the fields are marked.
    useEffect(() => {
        if (refusals > 0) {
            form.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
        }
    }, [refusals]);

    const { isDirty, isSubmitting } = formState;
    useUnsavedChanges(() => !leaving.current && (isDirty || contacts !== start));
    const backTo = existing ? `/counterparties/${existing.id}` : "/counterparties";

    /**
     * Saves the counterparty.
     * @param values The form values.
     */
    async function save(values: z.infer<typeof schema>): Promise<void> {
        if (contacts.some((contact) => Object.keys(contactProblems(contact)).length > 0)) {
            setChecked(true);
            setRefusals((count) => count + 1);
            return;
        }

        const body = {
            kind: values.kind,
            name: values.name,
            shortName: values.shortName || null,
            code: values.code || null,
            address: values.address || null,
            note: values.note || null,
            contacts: contactsOf(contacts),
        };
        try {
            let id = existing?.id;
            if (id) {
                await counterpartiesApi.update(id, { ...body, revision: existing?.revision ?? null });
            } else {
                id = await counterpartiesApi.create(body);
            }

            leaving.current = true;
            await refreshCounterparties(queryClient);
            toast(t`Контрагента збережено`);
            await navigate(`/counterparties/${id}`, { replace: true });
        } catch (failure) {
            if (edited?.refused(failure)) {
                return;
            }

            const message = describeError(failure, t`Не вдалося зберегти контрагента. Спробуйте ще раз.`);
            if (failure instanceof ApiError && failure.code === "counterparty_code_taken") {
                setError("code", { message }, { shouldFocus: true });
                return;
            }

            toast(message, { tone: "error" });
        }
    }

    const isEntity = kind === "LegalEntity";
    return (
        <>
            <PageHeader
                title={existing?.name ?? t`Новий контрагент`}
                breadcrumbs={[{ text: t`Контрагенти`, to: "/counterparties" }, { text: existing ? t`Редагування` : t`Новий контрагент` }]}
            />

            <StaleRecord title={t`Контрагента змінено в іншому місці`} />
            <form
                ref={form}
                className={layout.split}
                noValidate
                onSubmit={(event) => void handleSubmit(save, () => setChecked(true))(event)}
            >
                <div className={layout.stackLg}>
                    <Card title={t`Реквізити`}>
                        <div className={styles.formGrid}>
                            <Field label={t`Вид контрагента`} required>
                                {(ids) => (
                                    <Controller
                                        control={control}
                                        name="kind"
                                        render={({ field }) => (
                                            <Select
                                                {...ids}
                                                ref={field.ref}
                                                value={field.value}
                                                onChange={field.onChange}
                                                onBlur={field.onBlur}
                                                options={counterpartyKinds.map((item) => ({
                                                    value: item,
                                                    label: t(counterpartyKindNames[item]),
                                                }))}
                                            />
                                        )}
                                    />
                                )}
                            </Field>
                            <Field
                                label={isEntity ? t`Код ЄДРПОУ` : t`РНОКПП`}
                                required={kind !== "Individual"}
                                hint={isEntity ? t`8 цифр.` : t`10 цифр. Повністю його бачать лише ті, хто веде довідник контрагентів.`}
                                error={formState.errors.code?.message}
                            >
                                {(ids) => (
                                    <TextInput
                                        {...ids}
                                        {...register("code")}
                                        className={layout.mono}
                                        inputMode="numeric"
                                        maxLength={16}
                                        autoComplete="off"
                                    />
                                )}
                            </Field>
                            <Field label={t`Повна назва`} required error={formState.errors.name?.message} className={styles.full}>
                                {(ids) => <TextInput {...ids} {...register("name")} maxLength={300} autoComplete="off" />}
                            </Field>
                            <Field label={t`Коротка назва`} error={formState.errors.shortName?.message} className={styles.full}>
                                {(ids) => <TextInput {...ids} {...register("shortName")} maxLength={100} autoComplete="off" />}
                            </Field>
                            <Field label={t`Адреса`} error={formState.errors.address?.message} className={styles.full}>
                                {(ids) => <Textarea {...ids} {...register("address")} maxLength={500} rows={2} />}
                            </Field>
                            <Field
                                label={t`Примітка`}
                                hint={t`Її бачать усі, хто створює документи.`}
                                error={formState.errors.note?.message}
                                className={styles.full}
                            >
                                {(ids) => <Textarea {...ids} {...register("note")} maxLength={1000} rows={3} />}
                            </Field>
                        </div>
                    </Card>
                    <Card title={t`Контактні особи`}>
                        <ContactsField contacts={contacts} checked={checked} onChange={setContacts} />
                    </Card>
                </div>

                <div className={styles.side}>
                    <Card>
                        <div className={layout.stack}>
                            <Button type="submit" block icon={Save} busy={isSubmitting}>
                                {t`Зберегти`}
                            </Button>
                            <ButtonLink to={backTo} variant="secondary" block>
                                {t`Скасувати`}
                            </ButtonLink>
                        </div>
                    </Card>
                </div>
            </form>
        </>
    );
}
