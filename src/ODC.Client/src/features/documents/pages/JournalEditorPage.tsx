import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft, BookMarked, Save, Trash2 } from "lucide-react";
import { useRef, useState } from "react";
import { Controller, useForm, useWatch } from "react-hook-form";
import { useNavigate, useParams } from "react-router";
import { z } from "zod";
import { ApiError, describeError } from "@/shared/api/problem";
import type { RegistrationJournalDto } from "@/shared/api/schema";
import { documentFlowNames } from "@/shared/i18n/display";
import { kyivDay } from "@/shared/i18n/format";
import { insideQuotes } from "@/shared/lib/quotes";
import { EditedRecord, readAgain, StaleRecord } from "@/shared/ui/EditedRecord";
import { useEditedRecord } from "@/shared/lib/editedRecord";
import { useUnsavedChanges } from "@/shared/lib/unsavedChanges";
import { useAdminCrumbs } from "@/shared/session/useAdminCrumbs";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { Checkbox } from "@/shared/ui/Checkbox";
import { confirm } from "@/shared/ui/ConfirmHost";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Field } from "@/shared/ui/Field";
import { PageHeader } from "@/shared/ui/PageHeader";
import { Select } from "@/shared/ui/Select";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { journalsApi, journalsQuery, journalUnitsQuery, refreshJournals } from "@/features/documents/api/registrationApi";
import { maxTemplateLength } from "@/features/documents/lib/documentTypes";
import {
    defaultJournalTemplate,
    documentFlows,
    indexOf,
    journalTemplateProblem,
    journalTemplateTokens,
} from "@/features/documents/lib/registration";
import editor from "./DocumentTypeEditorPage.module.css";
import grid from "./documents.module.css";
import styles from "./journals.module.css";

/** The address of the list. */
const listAddress = "/admin/registration-journals";

/** The longest name of a journal (matches RegistrationJournal.NameMaxLength). */
const maxNameLength = 150;

/** The longest code (matches RegistrationJournal.CodeMaxLength). */
const maxCodeLength = 16;

/**
 * Creates or changes a registration journal.
 * @returns The page.
 */
export function JournalEditorPage() {
    const { t } = useLingui();
    const { id } = useParams();
    const hub = useAdminCrumbs();
    const journals = useQuery({ ...journalsQuery, enabled: id !== undefined });
    if (id !== undefined && journals.isPending) {
        return <SkeletonPage variant="form" />;
    }

    const existing = journals.data?.find((journal) => journal.id === id) ?? null;
    if (id !== undefined && existing === null) {
        return (
            <>
                <PageHeader title={t`Журнал реєстрації`} breadcrumbs={[...hub, { text: t`Журнали реєстрації`, to: listAddress }]} />
                {journals.data && (
                    <Card>
                        <EmptyState icon={BookMarked} title={t`Журнал не знайдено`} text={t`Можливо, його вже видалено.`}>
                            <ButtonLink to={listAddress} icon={ArrowLeft}>
                                {t`До журналів`}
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
            reload={() => readAgain(journals.refetch, (all) => all.find((journal) => journal.id === id))}
        >
            {(journal) => <JournalForm existing={journal} />}
        </EditedRecord>
    );
}

/**
 * The form of a journal. Its code and kind are chosen once: the indexes given already hold them.
 * @param props The journal being changed, or null for a new one.
 * @returns The form.
 */
function JournalForm({ existing }: { readonly existing: RegistrationJournalDto | null }) {
    const { t } = useLingui();
    const edited = useEditedRecord();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const hub = useAdminCrumbs();
    const units = useQuery(journalUnitsQuery);
    const leaving = useRef(false);
    const [deleting, setDeleting] = useState(false);
    const builtIn = existing?.isBuiltIn ?? false;
    const example = {
        code: t({ message: "ВИД", context: "document-number" }),
        unit: t({ message: "ПІДРОЗДІЛ", context: "document-number" }),
        day: kyivDay(new Date()),
    };
    const newCode = t({ message: "КОД", context: "document-number" });

    /**
     * The code an example of an index is made with.
     * @param code The code as typed.
     * @returns The code.
     */
    const codeOf = (code: string) => existing?.code ?? (code.trim().toUpperCase() || newCode);

    const schema = z
        .object({
            name: z
                .string()
                .trim()
                .min(1, t`Вкажіть назву.`)
                .max(maxNameLength),
            code: z
                .string()
                .trim()
                .min(1, t`Вкажіть код.`)
                .max(maxCodeLength)
                .regex(/^[A-Za-z0-9_-]+$/u, t`Лише латинські літери, цифри, «-» та «_».`),
            flow: z.enum(["Incoming", "Outgoing", "Internal"]),
            indexTemplate: z.string().trim().max(maxTemplateLength),
            sortOrder: z
                .number({ error: t`Вкажіть число.` })
                .int(t`Вкажіть ціле число.`)
                .min(0, t`Вкажіть число від 0 до 10 000.`)
                .max(10_000, t`Вкажіть число від 0 до 10 000.`),
            isActive: z.boolean(),
            unitIds: z.array(z.string()),
        })
        .superRefine((values, context) => {
            const problem = journalTemplateProblem(values.indexTemplate, codeOf(values.code), example);
            if (problem) {
                context.addIssue({ code: "custom", path: ["indexTemplate"], message: t(problem) });
            }
        });

    const { register, control, handleSubmit, setError, formState } = useForm({
        resolver: zodResolver(schema),
        defaultValues: {
            name: existing?.name ?? "",
            code: existing?.code ?? "",
            flow: existing?.flow ?? "Incoming",
            indexTemplate: existing?.indexTemplate ?? defaultJournalTemplate,
            sortOrder: existing?.sortOrder ?? 200,
            isActive: existing?.isActive ?? true,
            unitIds: existing?.unitIds ?? [],
        },
    });
    const [code, indexTemplate] = useWatch({ control, name: ["code", "indexTemplate"] });
    const wrongTemplate = journalTemplateProblem(indexTemplate, codeOf(code), example);
    const { isDirty, isSubmitting } = formState;
    useUnsavedChanges(() => !leaving.current && isDirty);

    /**
     * Saves the journal.
     * @param values The form values.
     */
    async function save(values: z.infer<typeof schema>): Promise<void> {
        const { code: chosenCode, flow, ...changes } = values;
        try {
            await (existing
                ? journalsApi.update(existing.id, { ...changes, revision: existing.revision })
                : journalsApi.create({ code: chosenCode, flow, ...changes }));
            leaving.current = true;
            await refreshJournals(queryClient);
            toast(t`Журнал збережено`);
            await navigate(listAddress, { replace: true });
        } catch (failure) {
            if (edited?.refused(failure)) {
                return;
            }

            if (failure instanceof ApiError && failure.code === "registration_journal_template_taken") {
                setError("indexTemplate", { message: failure.detail }, { shouldFocus: true });
                return;
            }

            toast(describeError(failure, t`Не вдалося зберегти журнал. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    /**
     * Deletes the journal after a confirmation.
     */
    async function remove(): Promise<void> {
        if (!existing) {
            return;
        }

        const name = insideQuotes(existing.name);
        const agreed = await confirm({
            title: t`Видалити журнал?`,
            text: t`Журнал «${name}» зникне для всіх реєстраторів організації.`,
            confirmText: t`Видалити`,
            danger: true,
        });
        if (!agreed) {
            return;
        }

        setDeleting(true);
        try {
            await journalsApi.remove(existing.id);
            leaving.current = true;
            toast(t`Журнал видалено`);
            // The list first: read again here, this page would say that what was just deleted cannot be found.
            await navigate(listAddress, { replace: true });
            await refreshJournals(queryClient);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося видалити журнал. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setDeleting(false);
        }
    }

    const templateError = wrongTemplate ? t(wrongTemplate) : formState.errors.indexTemplate?.message;
    return (
        <>
            <PageHeader
                title={existing?.name ?? t`Новий журнал`}
                breadcrumbs={[
                    ...hub,
                    { text: t`Журнали реєстрації`, to: listAddress },
                    { text: existing ? t`Редагування` : t`Новий журнал` },
                ]}
            >
                {existing && (
                    <div className={layout.cluster}>
                        <Badge tone="dashed">
                            <span className={layout.mono}>{existing.code}</span>
                        </Badge>
                        {builtIn && <Badge tone="outline">{t`Вбудований`}</Badge>}
                        <Badge>{t`Записів: ${existing.entryCount}`}</Badge>
                    </div>
                )}
            </PageHeader>

            <StaleRecord title={t`Журнал змінено в іншому місці`} />
            <form className={layout.split} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
                <div className={layout.stackLg}>
                    <Card title={t`Основне`}>
                        <div className={grid.formGrid}>
                            <Field
                                label={t`Назва`}
                                required
                                hint={builtIn ? t`Назва й код вбудованого журналу не змінюються.` : undefined}
                                error={formState.errors.name?.message}
                                className={grid.full}
                            >
                                {(ids) => <TextInput {...ids} {...register("name")} maxLength={maxNameLength} readOnly={builtIn} />}
                            </Field>
                            <Field
                                label={t`Код`}
                                required
                                hint={
                                    existing
                                        ? t`Код задають лише під час створення.`
                                        : t`Латиниця, цифри, «-», «_». Пізніше змінити його не можна.`
                                }
                                error={formState.errors.code?.message}
                            >
                                {(ids) => (
                                    <TextInput
                                        {...ids}
                                        {...register("code")}
                                        className={layout.mono}
                                        maxLength={maxCodeLength}
                                        readOnly={existing !== null}
                                    />
                                )}
                            </Field>
                            <Field label={t`Які документи реєструє`} hint={t`Після створення журналу не змінюється.`}>
                                {(ids) => (
                                    <Controller
                                        control={control}
                                        name="flow"
                                        render={({ field }) => (
                                            <Select
                                                {...ids}
                                                ref={field.ref}
                                                value={field.value}
                                                onChange={field.onChange}
                                                onBlur={field.onBlur}
                                                disabled={existing !== null}
                                                options={documentFlows.map((flow) => ({ value: flow, label: t(documentFlowNames[flow]) }))}
                                            />
                                        )}
                                    />
                                )}
                            </Field>
                            <Field
                                label={t`Порядок у списках`}
                                hint={t`Менше число — вище в переліку.`}
                                error={formState.errors.sortOrder?.message}
                            >
                                {(ids) => (
                                    <TextInput
                                        {...ids}
                                        {...register("sortOrder", { valueAsNumber: true })}
                                        type="number"
                                        inputMode="numeric"
                                        min={0}
                                        max={10_000}
                                    />
                                )}
                            </Field>
                            <div className={grid.full}>
                                <Checkbox
                                    {...register("isActive")}
                                    hint={t`У неактивному журналі нові документи не реєструють, а його записи можна читати.`}
                                >
                                    {t`Активний`}
                                </Checkbox>
                            </div>
                        </div>
                    </Card>

                    <Card
                        title={t`Індекс документа`}
                        subtitle={t`Лічильник починається щороку з одиниці й не має пропусків. Уже видані індекси не змінюються.`}
                    >
                        <div className={layout.stack}>
                            <Field label={t`Шаблон індексу`} required error={templateError}>
                                {(ids) => (
                                    <TextInput
                                        {...ids}
                                        {...register("indexTemplate")}
                                        className={layout.mono}
                                        maxLength={maxTemplateLength}
                                        placeholder={defaultJournalTemplate}
                                        spellCheck={false}
                                        autoComplete="off"
                                    />
                                )}
                            </Field>
                            {!wrongTemplate && (
                                <div className={editor.example} role="status">
                                    <span className={[layout.textSm, layout.muted].join(" ")}>{t`Приклад індексу`}</span>
                                    <span className={editor.number}>{indexOf(indexTemplate, codeOf(code), example)}</span>
                                </div>
                            )}
                            <dl className={editor.tokens}>
                                {journalTemplateTokens.map(({ token, meaning }) => (
                                    <div key={token}>
                                        <dt>{token}</dt>
                                        <dd>{t(meaning)}</dd>
                                    </div>
                                ))}
                            </dl>
                        </div>
                    </Card>

                    <Card
                        title={t`Підрозділи`}
                        subtitle={t`Документи яких підрозділів реєструє журнал, разом із підпорядкованими. Якщо не обрати жодного — усіх.`}
                    >
                        {units.data && (
                            <Controller
                                control={control}
                                name="unitIds"
                                render={({ field }) => (
                                    <ul className={styles.units} aria-label={t`Підрозділи`}>
                                        {units.data.map((unit) => (
                                            <li key={unit.id}>
                                                <Checkbox
                                                    checked={field.value.includes(unit.id)}
                                                    onChange={(event) =>
                                                        field.onChange(
                                                            event.target.checked
                                                                ? [...field.value, unit.id]
                                                                : field.value.filter((item) => item !== unit.id),
                                                        )
                                                    }
                                                >
                                                    {unit.name}
                                                </Checkbox>
                                            </li>
                                        ))}
                                    </ul>
                                )}
                            />
                        )}
                    </Card>
                </div>

                <div className={editor.side}>
                    <Card>
                        <div className={layout.stack}>
                            <Button type="submit" block icon={Save} busy={isSubmitting} disabled={deleting}>
                                {t`Зберегти`}
                            </Button>
                            {existing && !builtIn && (
                                <Button
                                    variant="dangerQuiet"
                                    block
                                    icon={Trash2}
                                    busy={deleting}
                                    disabled={isSubmitting || !existing.canDelete}
                                    onClick={() => void remove()}
                                >
                                    {t`Видалити журнал`}
                                </Button>
                            )}
                            {existing && !existing.canDelete && (
                                <span className={[layout.textSm, layout.muted].join(" ")}>
                                    {builtIn
                                        ? t`Вбудований журнал не видаляють. Зробіть його неактивним, якщо він не потрібен.`
                                        : t`Журнал має записи або його обрано для виду документа, тому видалити його не можна. Зробіть його неактивним, якщо він більше не потрібен.`}
                                </span>
                            )}
                        </div>
                    </Card>
                </div>
            </form>
        </>
    );
}
