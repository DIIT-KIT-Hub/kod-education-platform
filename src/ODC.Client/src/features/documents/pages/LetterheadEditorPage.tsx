import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft, Eye, PanelTop, Save, Trash2 } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { Controller, useForm, useWatch } from "react-hook-form";
import { useNavigate, useParams } from "react-router";
import { z } from "zod";
import { ApiError, describeError } from "@/shared/api/problem";
import type { LetterheadDto, LetterheadRequestDto } from "@/shared/api/schema";
import { insideQuotes } from "@/shared/lib/quotes";
import { EditedRecord, readAgain, StaleRecord } from "@/shared/ui/EditedRecord";
import { useEditedRecord } from "@/shared/lib/editedRecord";
import { useUnsavedChanges } from "@/shared/lib/unsavedChanges";
import { PdfDialog } from "@/shared/pdf/PdfDialog";
import { useAdminCrumbs } from "@/shared/session/useAdminCrumbs";
import layout from "@/shared/styles/layout.module.css";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { Checkbox } from "@/shared/ui/Checkbox";
import { confirm } from "@/shared/ui/ConfirmHost";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Field } from "@/shared/ui/Field";
import { PageHeader } from "@/shared/ui/PageHeader";
import { Select } from "@/shared/ui/Select";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { Textarea } from "@/shared/ui/Textarea";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { letterheadsApi, letterheadsQuery, refreshLetterheads } from "@/features/documents/api/letterheadsApi";
import {
    letterheadKindNames,
    letterheadKinds,
    letterheadLayoutNames,
    letterheadLayouts,
    letterheadLimits,
    letterheadsAddress,
} from "@/features/documents/lib/letterheads";
import grid from "./documents.module.css";
import styles from "./LetterheadEditorPage.module.css";

/**
 * A sample made of the form: the file and the address the viewer downloads it from.
 */
interface Sample {
    /** The PDF. */
    readonly file: Blob;
    /** Its address in this page, let go of when the window closes. */
    readonly url: string;
}

/**
 * Creates or changes a letterhead.
 * @returns The page.
 */
export function LetterheadEditorPage() {
    const { t } = useLingui();
    const { id } = useParams();
    const hub = useAdminCrumbs();
    const letterheads = useQuery({ ...letterheadsQuery, enabled: id !== undefined });
    if (id !== undefined && letterheads.isPending) {
        return <SkeletonPage variant="form" />;
    }

    const existing = letterheads.data?.find((letterhead) => letterhead.id === id) ?? null;
    if (id !== undefined && existing === null) {
        // A letterhead that is gone is the page's own state; the reason of a failed load is a toast.
        return (
            <>
                <PageHeader title={t`Бланк`} breadcrumbs={[...hub, { text: t`Бланки`, to: letterheadsAddress }]} />
                {letterheads.data && (
                    <Card>
                        <EmptyState icon={PanelTop} title={t`Бланк не знайдено`} text={t`Можливо, його вже видалено.`}>
                            <ButtonLink to={letterheadsAddress} icon={ArrowLeft}>
                                {t`До бланків`}
                            </ButtonLink>
                        </EmptyState>
                    </Card>
                )}
            </>
        );
    }

    return (
        <EditedRecord
            key={id ?? "new"}
            latest={existing}
            reload={() => readAgain(letterheads.refetch, (all) => all.find((letterhead) => letterhead.id === id))}
        >
            {(letterhead) => <LetterheadForm existing={letterhead} />}
        </EditedRecord>
    );
}

/**
 * The form of a letterhead with a sample of what it prints.
 * @param props The letterhead being changed, or null for a new one.
 * @returns The form.
 */
function LetterheadForm({ existing }: { readonly existing: LetterheadDto | null }) {
    const { t } = useLingui();
    const edited = useEditedRecord();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const hub = useAdminCrumbs();
    const leaving = useRef(false);
    const [deleting, setDeleting] = useState(false);
    const [making, setMaking] = useState(false);
    const [sample, setSample] = useState<Sample | null>(null);
    const typeNames = existing?.typeNames ?? [];

    const { long, short } = letterheadLimits;
    const schema = z
        .object({
            name: z
                .string()
                .trim()
                .min(1, t`Вкажіть назву.`)
                .max(letterheadLimits.name),
            kind: z.enum(letterheadKinds),
            layout: z.enum(letterheadLayouts),
            isActive: z.boolean(),
            higherBody: z.string().trim().max(long),
            fullName: z.string().trim().max(long),
            shortName: z.string().trim().max(short),
            usesDocumentUnit: z.boolean(),
            unit: z.string().trim().max(letterheadLimits.unit),
            kindName: z.string().trim().max(letterheadLimits.kindName),
            address: z.string().trim().max(long),
            phone: z.string().trim().max(short),
            email: z.string().trim().max(short),
            website: z.string().trim().max(short),
        })
        .superRefine((values, context) => {
            if (values.kind === "Specific" && !values.kindName) {
                context.addIssue({ code: "custom", path: ["kindName"], message: t`Вкажіть назву виду документа.` });
            }
        });
    type Values = z.infer<typeof schema>;

    const { register, control, handleSubmit, getValues, trigger, setError, formState } = useForm({
        resolver: zodResolver(schema),
        defaultValues: {
            name: existing?.name ?? "",
            kind: existing?.kind ?? "General",
            layout: existing?.layout ?? "Centered",
            isActive: existing?.isActive ?? true,
            higherBody: existing?.higherBody ?? "",
            fullName: existing?.fullName ?? "",
            shortName: existing?.shortName ?? "",
            usesDocumentUnit: existing?.usesDocumentUnit ?? false,
            unit: existing?.unit ?? "",
            kindName: existing?.kindName ?? "",
            address: existing?.address ?? "",
            phone: existing?.phone ?? "",
            email: existing?.email ?? "",
            website: existing?.website ?? "",
        },
    });
    const [kind, usesDocumentUnit] = useWatch({ control, name: ["kind", "usesDocumentUnit"] });
    const { isDirty, isSubmitting, errors } = formState;
    useUnsavedChanges(() => !leaving.current && isDirty);

    // The browser holds the sample only while its window is open.
    useEffect(() => {
        if (sample) {
            return () => URL.revokeObjectURL(sample.url);
        }

        return undefined;
    }, [sample]);

    /**
     * Saves the letterhead.
     * @param values The form values.
     */
    async function save(values: Values): Promise<void> {
        const body = requestOf(values);
        try {
            await (existing ? letterheadsApi.update(existing.id, { ...body, revision: existing.revision }) : letterheadsApi.create(body));
            leaving.current = true;
            await refreshLetterheads(queryClient);
            toast(t`Бланк збережено`);
            await navigate(letterheadsAddress, { replace: true });
        } catch (failure) {
            if (edited?.refused(failure)) {
                return;
            }

            if (failure instanceof ApiError && failure.code === "letterhead_taken") {
                setError("name", { message: failure.detail }, { shouldFocus: true });
                return;
            }

            toast(describeError(failure, t`Не вдалося зберегти бланк. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    /**
     * Shows a sample document on the letterhead as it is typed. A new letterhead needs no name for it.
     */
    async function showSample(): Promise<void> {
        setMaking(true);
        try {
            if (!(await trigger("kindName", { shouldFocus: true }))) {
                return;
            }

            const values = getValues();
            const file = await letterheadsApi.preview(requestOf({ ...values, name: values.name.trim() || t`Новий бланк` }));
            setSample({ file, url: URL.createObjectURL(file) });
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося створити зразок. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setMaking(false);
        }
    }

    /**
     * Deletes the letterhead after a confirmation.
     */
    async function remove(): Promise<void> {
        if (!existing) {
            return;
        }

        const name = insideQuotes(existing.name);
        const agreed = await confirm({
            title: t`Видалити бланк?`,
            text: t`Бланк «${name}» зникне з переліку. Уже сформовані документи не зміняться.`,
            confirmText: t`Видалити`,
            danger: true,
        });
        if (!agreed) {
            return;
        }

        setDeleting(true);
        try {
            await letterheadsApi.remove(existing.id);
            leaving.current = true;
            await refreshLetterheads(queryClient);
            toast(t`Бланк видалено`);
            await navigate(letterheadsAddress, { replace: true });
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося видалити бланк. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setDeleting(false);
        }
    }

    const usedBy = typeNames.join(", ");
    return (
        <>
            <PageHeader
                title={existing?.name ?? t`Новий бланк`}
                breadcrumbs={[
                    ...hub,
                    { text: t`Види документів`, to: "/admin/document-types" },
                    { text: t`Бланки`, to: letterheadsAddress },
                    { text: existing ? t`Редагування` : t`Новий бланк` },
                ]}
            />

            <StaleRecord title={t`Бланк змінено в іншому місці`} />
            <form className={layout.split} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
                <div className={layout.stackLg}>
                    <Card title={t`Основне`}>
                        <div className={grid.formGrid}>
                            <Field
                                label={t`Назва`}
                                required
                                hint={t`Її бачать лише ті, хто налаштовує види документів.`}
                                error={errors.name?.message}
                                className={grid.full}
                            >
                                {(ids) => <TextInput {...ids} {...register("name")} maxLength={letterheadLimits.name} />}
                            </Field>
                            <Field label={t`Призначення`} hint={t`Бланк для листів має ще адресу й контакти організації.`}>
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
                                                options={letterheadKinds.map((item) => ({
                                                    value: item,
                                                    label: t(letterheadKindNames[item]),
                                                }))}
                                            />
                                        )}
                                    />
                                )}
                            </Field>
                            <Field label={t`Розміщення реквізитів`}>
                                {(ids) => (
                                    <Controller
                                        control={control}
                                        name="layout"
                                        render={({ field }) => (
                                            <Select
                                                {...ids}
                                                ref={field.ref}
                                                value={field.value}
                                                onChange={field.onChange}
                                                onBlur={field.onBlur}
                                                options={letterheadLayouts.map((item) => ({
                                                    value: item,
                                                    label: t(letterheadLayoutNames[item]),
                                                }))}
                                            />
                                        )}
                                    />
                                )}
                            </Field>
                            {kind === "Specific" && (
                                <Field
                                    label={t`Назва виду на бланку`}
                                    required
                                    hint={t`Наприклад, НАКАЗ.`}
                                    error={errors.kindName?.message}
                                    className={grid.full}
                                >
                                    {(ids) => <TextInput {...ids} {...register("kindName")} maxLength={letterheadLimits.kindName} />}
                                </Field>
                            )}
                            <div className={grid.full}>
                                <Checkbox
                                    {...register("isActive")}
                                    hint={t`Неактивний бланк не можна обрати для виду документа. Види, які вже його мають, друкують на ньому далі.`}
                                >
                                    {t`Активний`}
                                </Checkbox>
                            </div>
                        </div>
                    </Card>

                    <Card title={t`Організація`} subtitle={t`Порожні рядки не друкуються.`}>
                        <div className={layout.stack}>
                            <Field label={t`Установа вищого рівня`} error={errors.higherBody?.message}>
                                {(ids) => (
                                    <Textarea {...ids} {...register("higherBody")} className={styles.lines} rows={2} maxLength={long} />
                                )}
                            </Field>
                            <Field
                                label={t`Повна назва організації`}
                                hint={t`Якщо залишити порожньою, кабінет візьме назву організації зі структури.`}
                                error={errors.fullName?.message}
                            >
                                {(ids) => (
                                    <Textarea {...ids} {...register("fullName")} className={styles.lines} rows={2} maxLength={long} />
                                )}
                            </Field>
                            <Field label={t`Скорочена назва організації`} error={errors.shortName?.message}>
                                {(ids) => <TextInput {...ids} {...register("shortName")} maxLength={short} />}
                            </Field>
                            <Checkbox {...register("usesDocumentUnit")} hint={t`Кабінет надрукує підрозділ, від якого створено документ.`}>
                                {t`Друкувати підрозділ документа`}
                            </Checkbox>
                            {!usesDocumentUnit && (
                                <Field label={t`Структурний підрозділ`} error={errors.unit?.message}>
                                    {(ids) => <TextInput {...ids} {...register("unit")} maxLength={letterheadLimits.unit} />}
                                </Field>
                            )}
                        </div>
                    </Card>

                    {kind === "Letter" && (
                        <Card
                            title={t`Довідкові дані`}
                            subtitle={t`Адреса й контакти під назвою організації. Код ЄДРПОУ кабінет бере з картки організації.`}
                        >
                            <div className={grid.formGrid}>
                                <Field label={t`Поштова адреса`} error={errors.address?.message} className={grid.full}>
                                    {(ids) => (
                                        <Textarea {...ids} {...register("address")} className={styles.lines} rows={2} maxLength={long} />
                                    )}
                                </Field>
                                <Field label={t`Телефон`} error={errors.phone?.message}>
                                    {(ids) => <TextInput {...ids} {...register("phone")} inputMode="tel" maxLength={short} />}
                                </Field>
                                <Field label={t`Електронна пошта`} error={errors.email?.message}>
                                    {(ids) => (
                                        <TextInput
                                            {...ids}
                                            {...register("email")}
                                            inputMode="email"
                                            autoCapitalize="none"
                                            maxLength={short}
                                        />
                                    )}
                                </Field>
                                <Field label={t`Вебсайт`} error={errors.website?.message}>
                                    {(ids) => (
                                        <TextInput
                                            {...ids}
                                            {...register("website")}
                                            inputMode="url"
                                            autoCapitalize="none"
                                            maxLength={short}
                                        />
                                    )}
                                </Field>
                            </div>
                        </Card>
                    )}
                </div>

                <div className={styles.side}>
                    <Card>
                        <div className={layout.stack}>
                            <Button type="submit" block icon={Save} busy={isSubmitting} disabled={deleting}>
                                {t`Зберегти`}
                            </Button>
                            <Button variant="secondary" block icon={Eye} busy={making} onClick={() => void showSample()}>
                                {t`Переглянути зразок`}
                            </Button>
                            {existing && (
                                <Button
                                    variant="dangerQuiet"
                                    block
                                    icon={Trash2}
                                    busy={deleting}
                                    disabled={isSubmitting || typeNames.length > 0}
                                    onClick={() => void remove()}
                                >
                                    {t`Видалити бланк`}
                                </Button>
                            )}
                            {typeNames.length > 0 && (
                                <span className={[layout.textSm, layout.muted, styles.note].join(" ")}>
                                    {t`Бланк обрано для видів: ${usedBy}. Тому видалити його не можна, але можна зробити неактивним.`}
                                </span>
                            )}
                            <span className={[layout.textSm, layout.muted].join(" ")}>
                                {t`Реквізити розміщуються за схемою з ДСТУ 4163:2020. Перевірте зразок за інструкцією з діловодства Вашої організації.`}
                            </span>
                        </div>
                    </Card>
                </div>
            </form>

            {/* Outside the form: Enter in the viewer's page number would submit it. */}
            <PdfDialog
                open={sample !== null}
                onClose={() => setSample(null)}
                fileName={t`Зразок документа`}
                downloadUrl={sample?.url ?? ""}
                load={() => (sample?.file ?? new Blob()).arrayBuffer()}
            />
        </>
    );
}

/**
 * Makes one line of a text typed in a field that takes several.
 * @param text The text.
 * @returns The line, without spaces around it.
 */
function oneLine(text: string): string {
    return text.trim().replace(/\s*\n\s*/gu, " ");
}

/**
 * What the server is sent: an empty text is none.
 * @param values The form values.
 * @returns The request.
 */
function requestOf(values: {
    readonly [Key in keyof LetterheadRequestDto]-?: NonNullable<LetterheadRequestDto[Key]>;
}): LetterheadRequestDto {
    return {
        name: values.name,
        kind: values.kind,
        layout: values.layout,
        isActive: values.isActive,
        higherBody: oneLine(values.higherBody) || null,
        fullName: oneLine(values.fullName) || null,
        shortName: values.shortName.trim() || null,
        usesDocumentUnit: values.usesDocumentUnit,
        unit: values.usesDocumentUnit ? null : values.unit.trim() || null,
        kindName: values.kindName.trim() || null,
        address: oneLine(values.address) || null,
        phone: values.phone.trim() || null,
        email: values.email.trim() || null,
        website: values.website.trim() || null,
    };
}
