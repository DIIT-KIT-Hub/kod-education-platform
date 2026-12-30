import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft, Files, Save, Trash2 } from "lucide-react";
import { useRef, useState } from "react";
import { flushSync } from "react-dom";
import { Controller, useForm, useWatch } from "react-hook-form";
import { useNavigate, useParams } from "react-router";
import { z } from "zod";
import { describeError } from "@/shared/api/problem";
import type { DocumentTypeDto } from "@/shared/api/schema";
import { documentFlowNames } from "@/shared/i18n/display";
import { kyivDay } from "@/shared/i18n/format";
import { insideQuotes } from "@/shared/lib/quotes";
import { EditedRecord, readAgain, StaleRecord } from "@/shared/ui/EditedRecord";
import { useEditedRecord } from "@/shared/lib/editedRecord";
import { useUnsavedChanges } from "@/shared/lib/unsavedChanges";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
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
import { Textarea } from "@/shared/ui/Textarea";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { savedRoutesQuery } from "@/features/documents/api/documentsApi";
import { documentTypesApi, managedTypesQuery, refreshDocumentTypes } from "@/features/documents/api/documentTypesApi";
import { journalsQuery } from "@/features/documents/api/registrationApi";
import { DocumentTemplates } from "@/features/documents/components/DocumentTemplates";
import { TypeFieldsBuilder } from "@/features/documents/components/TypeFieldsBuilder";
import { TypeLetterhead } from "@/features/documents/components/TypeLetterhead";
import { TypeSigns } from "@/features/documents/components/TypeSigns";
import {
    defaultTemplate,
    definitionsOf,
    draftsOf,
    maxTemplateLength,
    numberOf,
    problemsOf,
    templateProblem,
    templateTokens,
} from "@/features/documents/lib/documentTypes";
import { signDraftsOf, signsAreRight, signsToSend } from "@/features/documents/lib/typeSigns";
import styles from "./DocumentTypeEditorPage.module.css";
import grid from "./documents.module.css";

/** The address of the list. */
const listAddress = "/admin/document-types";

/**
 * Creates or changes a type of documents.
 * @returns The page.
 */
export function DocumentTypeEditorPage() {
    const { t } = useLingui();
    const { id } = useParams();
    const hub = useAdminCrumbs();
    const types = useQuery({ ...managedTypesQuery, enabled: id !== undefined });

    if (id !== undefined && types.isPending) {
        return <SkeletonPage variant="form" />;
    }

    const existing = types.data?.find((type) => type.id === id) ?? null;
    if (id !== undefined && existing === null) {
        // A type that is gone is the page's own state; the reason of a failed load is a toast.
        return (
            <>
                <PageHeader title={t`Вид документа`} breadcrumbs={[...hub, { text: t`Види документів`, to: listAddress }]} />
                {types.data && (
                    <Card>
                        <EmptyState icon={Files} title={t`Вид документа не знайдено`} text={t`Можливо, його вже видалено.`}>
                            <ButtonLink to={listAddress} icon={ArrowLeft}>
                                {t`До видів документів`}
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
            reload={() => readAgain(types.refetch, (all) => all.find((type) => type.id === id))}
        >
            {(type) => <DocumentTypeForm existing={type} />}
        </EditedRecord>
    );
}

/**
 * The form of a type.
 * @param props The type being changed, or null for a new one.
 * @returns The form.
 */
function DocumentTypeForm({ existing }: { readonly existing: DocumentTypeDto | null }) {
    const { t } = useLingui();
    const edited = useEditedRecord();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const hub = useAdminCrumbs();
    // The base routes are read by whoever creates documents; without that right the chosen one only stays as it is.
    const readsRoutes = hasPermission(useCurrentUser(), Permissions.documentsCreate);
    const routes = useQuery({ ...savedRoutesQuery, enabled: readsRoutes });
    const journals = useQuery(journalsQuery);
    const form = useRef<HTMLFormElement>(null);
    const leaving = useRef(false);
    const [deleting, setDeleting] = useState(false);
    const [checked, setChecked] = useState(false);
    const [start] = useState(() => draftsOf(existing?.fields ?? []));
    const [fields, setFields] = useState<ReturnType<typeof draftsOf>>(start);
    const [letterhead, setLetterhead] = useState(existing?.letterhead ?? null);
    const [startSigns] = useState(() => signDraftsOf(existing?.signs ?? null));
    const [signs, setSigns] = useState(startSigns);
    const builtIn = existing?.isBuiltIn ?? false;
    const day = kyivDay(new Date());
    const unit = t({ message: "ПІДРОЗДІЛ", context: "document-number" });
    const newCode = t({ message: "КОД", context: "document-number" });

    /**
     * What an example of a number is made for.
     * @param code The code as typed.
     * @returns The example.
     */
    const exampleOf = (code: string) => ({ code: existing?.code ?? (code.trim().toUpperCase() || newCode), unit, day });

    const schema = z
        .object({
            name: z
                .string()
                .trim()
                .min(1, t`Вкажіть назву.`)
                .max(100),
            code: z
                .string()
                .trim()
                .min(1, t`Вкажіть код.`)
                .max(32)
                .regex(/^[A-Za-z0-9_-]+$/u, t`Лише латинські літери, цифри, «-» та «_».`),
            description: z.string().trim().max(500),
            sortOrder: z
                .number({ error: t`Вкажіть число.` })
                .int(t`Вкажіть ціле число.`)
                .min(0, t`Вкажіть число від 0 до 10 000.`)
                .max(10_000, t`Вкажіть число від 0 до 10 000.`),
            isActive: z.boolean(),
            isContract: z.boolean(),
            requiresSignedResolutions: z.boolean(),
            numberTemplate: z.string().trim().max(maxTemplateLength),
            hasOwnNumbers: z.boolean(),
            numberedAt: z.enum(["OnCreation", "OnRegistration"]),
            journalId: z.string(),
            defaultRouteId: z.string(),
        })
        .superRefine((values, context) => {
            const problem = templateProblem(values.numberTemplate, values.hasOwnNumbers, exampleOf(values.code));
            if (problem) {
                context.addIssue({ code: "custom", path: ["numberTemplate"], message: t(problem) });
            }
        });

    const { register, control, handleSubmit, formState } = useForm({
        resolver: zodResolver(schema),
        defaultValues: {
            name: existing?.name ?? "",
            code: existing?.code ?? "",
            description: existing?.description ?? "",
            sortOrder: existing?.sortOrder ?? 200,
            isActive: existing?.isActive ?? true,
            isContract: existing?.isContract ?? false,
            requiresSignedResolutions: existing?.requiresSignedResolutions ?? false,
            numberTemplate: existing?.numberTemplate ?? defaultTemplate,
            hasOwnNumbers: existing?.hasOwnNumbers ?? false,
            numberedAt: existing?.numberedAt ?? "OnCreation",
            journalId: existing?.journalId ?? "",
            defaultRouteId: existing?.defaultRouteId ?? "",
        },
    });
    const [code, numberTemplate, hasOwnNumbers, numberedAt, journalId] = useWatch({
        control,
        name: ["code", "numberTemplate", "hasOwnNumbers", "numberedAt", "journalId"],
    });
    const onRegistration = numberedAt === "OnRegistration";
    const example = exampleOf(code);
    const wrongTemplate = templateProblem(numberTemplate, hasOwnNumbers, example);
    const { isDirty, isSubmitting } = formState;
    const changed =
        isDirty ||
        JSON.stringify(fields) !== JSON.stringify(start) ||
        JSON.stringify(letterhead) !== JSON.stringify(existing?.letterhead ?? null) ||
        JSON.stringify(signsToSend(signs)) !== JSON.stringify(signsToSend(startSigns));
    useUnsavedChanges(() => !leaving.current && changed);

    const baseRoutes = (routes.data ?? []).filter((route) => route.isShared);
    const chosenRouteId = existing?.defaultRouteId;
    const routeOptions = [
        { value: "", label: t`Без маршруту` },
        // The chosen route stays on offer while its name is not known here.
        ...(chosenRouteId && !baseRoutes.some((route) => route.id === chosenRouteId)
            ? [{ value: chosenRouteId, label: t`Обраний маршрут` }]
            : []),
        ...baseRoutes.map((route) => ({ value: route.id, label: route.name })),
    ];

    // The end of a route registers only what the organization itself made: incoming documents have a form of their own.
    const ownJournals = (journals.data ?? []).filter(
        (journal) => journal.flow !== "Incoming" && (journal.isActive || journal.id === existing?.journalId),
    );
    const journalOptions = [
        { value: "", label: t`Обирає реєстратор` },
        // The chosen journal stays on offer while its name is not known here.
        ...(journalId && !ownJournals.some((journal) => journal.id === journalId) ? [{ value: journalId, label: t`Обраний журнал` }] : []),
        ...ownJournals.map((journal) => ({ value: journal.id, label: `${journal.name} · ${t(documentFlowNames[journal.flow])}` })),
    ];

    /**
     * Shows what is wrong with the fields and leads to the first of them.
     */
    function showProblems(): void {
        // The marks must be on the page before the focus looks for them: a frame may come before React draws them.
        flushSync(() => setChecked(true));
        form.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
    }

    /**
     * Adds a field the letterhead reads; its name takes the focus among the own fields.
     * @param field The field.
     */
    function addField(field: (typeof fields)[number]): void {
        flushSync(() => setFields([...fields, field]));
        form.current?.querySelector<HTMLElement>(`[data-field="${field.id}"] input`)?.focus();
    }

    /**
     * Saves the type.
     * @param values The form values.
     */
    async function save(values: z.infer<typeof schema>): Promise<void> {
        if (fields.some((field) => Object.keys(problemsOf(field, fields)).length > 0) || !signsAreRight(signs)) {
            showProblems();
            return;
        }

        const body = {
            ...values,
            description: values.description || null,
            defaultRouteId: values.defaultRouteId || null,
            journalId: (values.numberedAt === "OnRegistration" && values.journalId) || null,
            fields: definitionsOf(fields),
            letterhead,
            signs: signsToSend(signs),
        };
        try {
            await (existing
                ? documentTypesApi.update(existing.id, { ...body, revision: existing.revision })
                : documentTypesApi.create(body));
            leaving.current = true;
            await refreshDocumentTypes(queryClient);
            toast(t`Вид документа збережено`);
            await navigate(listAddress, { replace: true });
        } catch (failure) {
            if (edited?.refused(failure)) {
                return;
            }

            toast(describeError(failure, t`Не вдалося зберегти вид документа. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    /**
     * Deletes the type after a confirmation.
     */
    async function remove(): Promise<void> {
        if (!existing) {
            return;
        }

        const name = insideQuotes(existing.name);
        const agreed = await confirm({
            title: t`Видалити вид документа?`,
            text: t`Вид «${name}» зникне з переліку для всіх авторів організації.`,
            confirmText: t`Видалити`,
            danger: true,
        });
        if (!agreed) {
            return;
        }

        setDeleting(true);
        try {
            await documentTypesApi.remove(existing.id);
            leaving.current = true;
            toast(t`Вид документа видалено`);
            // The list first: read again here, this page would say that what was just deleted cannot be found.
            await navigate(listAddress, { replace: true });
            await refreshDocumentTypes(queryClient);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося видалити вид документа. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setDeleting(false);
        }
    }

    return (
        <>
            <PageHeader
                title={existing?.name ?? t`Новий вид документа`}
                breadcrumbs={[
                    ...hub,
                    { text: t`Види документів`, to: listAddress },
                    { text: existing ? t`Редагування` : t`Новий вид документа` },
                ]}
            >
                {existing && (
                    <div className={layout.cluster}>
                        <Badge tone="dashed">
                            <span className={layout.mono}>{existing.code}</span>
                        </Badge>
                        {builtIn && <Badge tone="outline">{t`Вбудований`}</Badge>}
                        <Badge>{t`Документів: ${existing.documentsCount}`}</Badge>
                    </div>
                )}
            </PageHeader>

            <StaleRecord title={t`Вид документа змінено в іншому місці`} />
            <form
                ref={form}
                className={layout.split}
                noValidate
                onSubmit={(event) => void handleSubmit(save, () => setChecked(true))(event)}
            >
                <div className={layout.stackLg}>
                    <Card title={t`Основне`}>
                        <div className={grid.formGrid}>
                            <Field
                                label={t`Назва`}
                                required
                                hint={builtIn ? t`Назва й код вбудованого виду не змінюються.` : t`Її бачать автори та читачі документів.`}
                                error={formState.errors.name?.message}
                            >
                                {(ids) => <TextInput {...ids} {...register("name")} maxLength={100} readOnly={builtIn} />}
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
                                        maxLength={32}
                                        placeholder="INVOICE"
                                        readOnly={existing !== null}
                                    />
                                )}
                            </Field>
                            <Field
                                label={t`Опис`}
                                hint={t`Підказка авторові під час вибору виду.`}
                                error={formState.errors.description?.message}
                                className={grid.full}
                            >
                                {(ids) => <Textarea {...ids} {...register("description")} maxLength={500} rows={2} />}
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
                            <Field
                                label={t`Маршрут за замовчуванням`}
                                hint={
                                    readsRoutes
                                        ? t`Базовий маршрут організації, з якого починається новий документ. Автор може його змінити.`
                                        : t`Щоб обрати інший маршрут, потрібен дозвіл на створення документів.`
                                }
                            >
                                {(ids) => (
                                    <Controller
                                        control={control}
                                        name="defaultRouteId"
                                        render={({ field }) => (
                                            <Select
                                                {...ids}
                                                ref={field.ref}
                                                value={field.value}
                                                onChange={field.onChange}
                                                onBlur={field.onBlur}
                                                disabled={!readsRoutes}
                                                options={routeOptions}
                                            />
                                        )}
                                    />
                                )}
                            </Field>
                            <div className={grid.full}>
                                <Checkbox
                                    {...register("isActive")}
                                    hint={t`Неактивний вид не можна обрати для нового документа. Наявні документи його зберігають.`}
                                >
                                    {t`Активний`}
                                </Checkbox>
                            </div>
                            <div className={grid.full}>
                                <Checkbox
                                    {...register("isContract")}
                                    hint={t`Такий документ має умови: сторони, суму, строк. Він потрапляє до реєстру договорів, а кабінет нагадує про його строк.`}
                                >
                                    {t`Це договір`}
                                </Checkbox>
                            </div>
                            <div className={grid.full}>
                                <Checkbox
                                    {...register("requiresSignedResolutions")}
                                    hint={t`Виконавці отримають доручення лише після того, як автор підпише його своїм ключем. На вже дані доручення це не впливає.`}
                                >
                                    {t`Доручення за документом підписує автор`}
                                </Checkbox>
                            </div>
                        </div>
                    </Card>

                    <Card
                        title={t`Нумерація`}
                        subtitle={t`Як виглядає реєстраційний номер нового документа. Уже видані номери не змінюються.`}
                    >
                        <div className={layout.stack}>
                            <Field
                                label={t`Номер присвоюється`}
                                hint={
                                    onRegistration
                                        ? t`До реєстрації документ не має номера й показується як «Проєкт».`
                                        : t`Документ має номер від самого початку.`
                                }
                            >
                                {(ids) => (
                                    <Controller
                                        control={control}
                                        name="numberedAt"
                                        render={({ field }) => (
                                            <Select
                                                {...ids}
                                                ref={field.ref}
                                                value={field.value}
                                                onChange={field.onChange}
                                                onBlur={field.onBlur}
                                                options={[
                                                    { value: "OnCreation", label: t`Під час створення документа` },
                                                    { value: "OnRegistration", label: t`Під час реєстрації в журналі` },
                                                ]}
                                            />
                                        )}
                                    />
                                )}
                            </Field>
                            {onRegistration && (
                                <Field
                                    label={t`Журнал реєстрації`}
                                    hint={t`Документ зареєструють у ньому, щойно маршрут завершиться. Без журналу документ чекатиме на реєстратора.`}
                                >
                                    {(ids) => (
                                        <Controller
                                            control={control}
                                            name="journalId"
                                            render={({ field }) => (
                                                <Select
                                                    {...ids}
                                                    ref={field.ref}
                                                    value={field.value}
                                                    onChange={field.onChange}
                                                    onBlur={field.onBlur}
                                                    options={journalOptions}
                                                />
                                            )}
                                        />
                                    )}
                                </Field>
                            )}
                            {onRegistration && (
                                <p className={[layout.textSm, layout.muted].join(" ")}>
                                    {t`Індекс складає журнал за своїм шаблоном. Шаблон нижче діє для документів із номером від створення.`}
                                </p>
                            )}
                            <Field label={t`Шаблон номера`} required error={wrongTemplate ? t(wrongTemplate) : undefined}>
                                {(ids) => (
                                    <TextInput
                                        {...ids}
                                        {...register("numberTemplate")}
                                        className={layout.mono}
                                        maxLength={maxTemplateLength}
                                        placeholder={defaultTemplate}
                                        spellCheck={false}
                                        autoComplete="off"
                                    />
                                )}
                            </Field>
                            {!wrongTemplate && (
                                <div className={styles.example} role="status">
                                    <span className={[layout.textSm, layout.muted].join(" ")}>{t`Приклад номера`}</span>
                                    <span className={styles.number}>{numberOf(numberTemplate.trim() || defaultTemplate, example)}</span>
                                </div>
                            )}
                            <dl className={styles.tokens}>
                                {templateTokens.map(({ token, meaning }) => (
                                    <div key={token}>
                                        <dt>{token}</dt>
                                        <dd>{t(meaning)}</dd>
                                    </div>
                                ))}
                            </dl>
                            <Checkbox
                                {...register("hasOwnNumbers")}
                                hint={t`Щороку з одиниці, без пропусків. Інакше номери спільні для всіх видів без власної нумерації.`}
                            >
                                {t`Власна нумерація цього виду`}
                            </Checkbox>
                        </div>
                    </Card>

                    <Card
                        title={t`Власні поля`}
                        subtitle={t`Автор заповнює їх у документі, а картка й експорт реєстру показують. Зміни не торкаються вже збережених значень.`}
                    >
                        <TypeFieldsBuilder fields={fields} checked={checked} onChange={(next) => setFields([...next])} />
                    </Card>

                    <TypeLetterhead value={letterhead} onChange={setLetterhead} fields={fields} onAddField={addField} />

                    <Card
                        title={t`Як упізнати`}
                        subtitle={t`Слова, за якими кабінет пропонує цей вид для обраного файлу. Вид обирає людина: кабінет його лише пропонує.`}
                    >
                        <TypeSigns signs={signs} defaults={existing?.defaultSigns ?? []} checked={checked} onChange={setSigns} />
                    </Card>
                </div>

                <div className={styles.side}>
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
                                    {t`Видалити вид`}
                                </Button>
                            )}
                            {existing && !existing.canDelete && (
                                <span className={[layout.textSm, layout.muted].join(" ")}>
                                    {builtIn
                                        ? t`Вбудований вид не видаляють. Зробіть його неактивним, якщо він не потрібен.`
                                        : t`Цей вид мають документи, тому видалити його не можна. Зробіть його неактивним, якщо він більше не потрібен.`}
                                </span>
                            )}
                        </div>
                    </Card>
                </div>
            </form>

            {/* Saved apart from the type, each change at once: inside the form Enter in their windows would submit it. */}
            {existing && <DocumentTemplates typeId={existing.id} />}
        </>
    );
}
