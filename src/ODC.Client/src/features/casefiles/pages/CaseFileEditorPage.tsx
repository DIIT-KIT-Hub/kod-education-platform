import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Save } from "lucide-react";
import { useRef } from "react";
import { Controller, useForm, useWatch } from "react-hook-form";
import { useNavigate, useParams } from "react-router";
import { z } from "zod";
import { ApiError, describeError } from "@/shared/api/problem";
import type { CaseFileDetailsDto } from "@/shared/api/schema";
import { caseRetentionKindNames } from "@/shared/i18n/display";
import { kyivDay } from "@/shared/i18n/format";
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
import { caseFileQuery, caseFilesApi, caseFileUnitsQuery, refreshCaseFiles } from "@/features/casefiles/api/caseFilesApi";
import { CaseMissing } from "@/features/casefiles/components/CaseMissing";
import { caseRetentionKinds, caseYears, maxRetentionYears } from "@/features/casefiles/lib/caseFiles";
import styles from "./casefiles.module.css";

/**
 * Adds a case to the nomenclature or changes an open one.
 * @returns The page.
 */
export function CaseFileEditorPage() {
    const { id } = useParams();
    const caseFile = useQuery({ ...caseFileQuery(id ?? ""), enabled: id !== undefined });
    if (id === undefined) {
        return <CaseFileForm key="new" existing={null} />;
    }

    if (caseFile.isPending) {
        return <SkeletonPage variant="form" />;
    }

    // A failed refresh in the background keeps the form with what was typed.
    if (!caseFile.data) {
        return <CaseMissing error={caseFile.error} />;
    }

    return (
        <EditedRecord key={id} latest={caseFile.data} reload={() => readAgain(caseFile.refetch, (found) => found)}>
            {(found) => <CaseFileForm existing={found} />}
        </EditedRecord>
    );
}

/**
 * The form of a case.
 * @param props The case being changed, or null for a new one.
 * @returns The form.
 */
function CaseFileForm({ existing }: { readonly existing: CaseFileDetailsDto | null }) {
    const { t } = useLingui();
    const edited = useEditedRecord();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const leaving = useRef(false);
    const units = useQuery(caseFileUnitsQuery);
    const { first, last } = caseYears;
    const most = maxRetentionYears;

    const schema = z
        .object({
            year: z.string().trim(),
            index: z
                .string()
                .trim()
                .min(1, t`Вкажіть індекс справи.`)
                .max(32),
            title: z
                .string()
                .trim()
                .min(1, t`Вкажіть заголовок справи.`)
                .max(500),
            organizationUnitId: z.string().min(1, t`Оберіть підрозділ.`),
            retentionKind: z.enum(["Years", "Permanent", "UntilNoLongerNeeded"]),
            retentionYears: z.string().trim(),
            scheduleReference: z.string().trim().max(200),
            notes: z.string().trim().max(2000),
        })
        .superRefine((values, context) => {
            if (!isWhole(values.year, first, last)) {
                context.addIssue({ code: "custom", path: ["year"], message: t`Вкажіть рік від ${first} до ${last}.` });
            }

            if (values.retentionKind === "Years" && !isWhole(values.retentionYears, 1, most)) {
                context.addIssue({ code: "custom", path: ["retentionYears"], message: t`Вкажіть від 1 до ${most} років.` });
            }
        });

    const { register, control, handleSubmit, formState, setError } = useForm({
        resolver: zodResolver(schema),
        defaultValues: {
            year: String(existing?.year ?? kyivDay(new Date()).slice(0, 4)),
            index: existing?.index ?? "",
            title: existing?.title ?? "",
            organizationUnitId: existing?.organizationUnitId ?? "",
            retentionKind: existing?.retentionKind ?? "Years",
            retentionYears: String(existing?.retentionYears ?? (existing ? "" : 5)),
            scheduleReference: existing?.scheduleReference ?? "",
            notes: existing?.notes ?? "",
        },
    });
    const kind = useWatch({ control, name: "retentionKind" });
    const { errors, isDirty, isSubmitting } = formState;
    useUnsavedChanges(() => !leaving.current && isDirty);

    /**
     * Saves the case.
     * @param values The form values.
     */
    async function save(values: z.infer<typeof schema>): Promise<void> {
        const body = {
            year: Number(values.year),
            index: values.index,
            title: values.title,
            organizationUnitId: values.organizationUnitId,
            retentionKind: values.retentionKind,
            retentionYears: values.retentionKind === "Years" ? Number(values.retentionYears) : null,
            scheduleReference: values.scheduleReference || null,
            notes: values.notes || null,
        };
        try {
            let id = existing?.id;
            if (id) {
                await caseFilesApi.update(id, { ...body, revision: existing?.revision ?? null });
            } else {
                id = await caseFilesApi.create(body);
            }

            leaving.current = true;
            await refreshCaseFiles(queryClient);
            toast(t`Справу збережено`);
            await navigate(`/case-files/${id}`, { replace: true });
        } catch (failure) {
            if (edited?.refused(failure)) {
                return;
            }

            const message = describeError(failure, t`Не вдалося зберегти справу. Спробуйте ще раз.`);
            if (failure instanceof ApiError && failure.code === "casefile_index_taken") {
                setError("index", { message }, { shouldFocus: true });
                return;
            }

            toast(message, { tone: "error" });
        }
    }

    const page = existing ? t`Редагування справи` : t`Нова справа`;
    return (
        <>
            <PageHeader
                width="form"
                title={page}
                subtitle={existing?.title}
                breadcrumbs={[{ text: t`Справи`, to: "/case-files" }, { text: page }]}
            />
            <StaleRecord title={t`Справу змінено в іншому місці`} />
            <form className={layout.stackLg} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
                <Card title={t`Справа`}>
                    <div className={styles.formGrid}>
                        <Field
                            label={t`Рік`}
                            required
                            hint={existing ? t`Рік справи змінити не можна.` : undefined}
                            error={errors.year?.message}
                        >
                            {(ids) => (
                                <TextInput {...ids} {...register("year")} inputMode="numeric" maxLength={4} readOnly={existing !== null} />
                            )}
                        </Field>
                        <Field label={t`Індекс`} required hint={t`Наприклад, 01-05.`} error={errors.index?.message}>
                            {(ids) => (
                                <TextInput {...ids} {...register("index")} className={layout.mono} maxLength={32} autoComplete="off" />
                            )}
                        </Field>
                        <Field label={t`Заголовок`} required error={errors.title?.message} className={styles.full}>
                            {(ids) => <Textarea {...ids} {...register("title")} maxLength={500} rows={2} />}
                        </Field>
                        <Field label={t`Підрозділ`} required error={errors.organizationUnitId?.message} className={styles.full}>
                            {(ids) => (
                                <Controller
                                    control={control}
                                    name="organizationUnitId"
                                    render={({ field }) => (
                                        <Select
                                            {...ids}
                                            ref={field.ref}
                                            value={field.value}
                                            onChange={field.onChange}
                                            onBlur={field.onBlur}
                                            placeholder={t`Оберіть підрозділ`}
                                            options={(units.data ?? []).map((unit) => ({
                                                value: unit.id,
                                                label: unit.name,
                                                depth: unit.depth,
                                            }))}
                                        />
                                    )}
                                />
                            )}
                        </Field>
                    </div>
                </Card>
                <Card title={t`Зберігання`}>
                    <div className={styles.formGrid}>
                        <Field label={t`Скільки зберігати`} required>
                            {(ids) => (
                                <Controller
                                    control={control}
                                    name="retentionKind"
                                    render={({ field }) => (
                                        <Select
                                            {...ids}
                                            ref={field.ref}
                                            value={field.value}
                                            onChange={field.onChange}
                                            onBlur={field.onBlur}
                                            options={caseRetentionKinds.map((item) => ({
                                                value: item,
                                                label: t(caseRetentionKindNames[item]),
                                            }))}
                                        />
                                    )}
                                />
                            )}
                        </Field>
                        {kind === "Years" && (
                            <Field
                                label={t`Кількість років`}
                                required
                                hint={t`Строк рахується з 1 січня року, що настає після закриття справи.`}
                                error={errors.retentionYears?.message}
                            >
                                {(ids) => <TextInput {...ids} {...register("retentionYears")} inputMode="numeric" maxLength={2} />}
                            </Field>
                        )}
                        <Field
                            label={t`Стаття переліку`}
                            hint={t`Підстава строку: стаття переліку документів, за яким працює організація.`}
                            error={errors.scheduleReference?.message}
                            className={styles.full}
                        >
                            {(ids) => <TextInput {...ids} {...register("scheduleReference")} maxLength={200} autoComplete="off" />}
                        </Field>
                        <Field label={t`Примітки`} error={errors.notes?.message} className={styles.full}>
                            {(ids) => <Textarea {...ids} {...register("notes")} maxLength={2000} rows={3} />}
                        </Field>
                    </div>
                </Card>
                <div className={layout.cluster}>
                    <Button type="submit" icon={Save} busy={isSubmitting}>
                        {t`Зберегти справу`}
                    </Button>
                    <ButtonLink to={existing ? `/case-files/${existing.id}` : "/case-files"} variant="secondary">
                        {t`Скасувати`}
                    </ButtonLink>
                </div>
            </form>
        </>
    );
}

/**
 * Whether a typed text is a whole number within limits.
 * @param text The text.
 * @param least The least number.
 * @param most The greatest number.
 * @returns Whether it is.
 */
function isWhole(text: string, least: number, most: number): boolean {
    return /^\d+$/.test(text) && Number(text) >= least && Number(text) <= most;
}
