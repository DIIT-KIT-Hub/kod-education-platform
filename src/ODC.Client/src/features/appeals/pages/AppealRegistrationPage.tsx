import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Save } from "lucide-react";
import { useRef, useState } from "react";
import { Controller, useForm, useWatch } from "react-hook-form";
import { Link, useNavigate } from "react-router";
import { z } from "zod";
import { mayHaveBeenMade } from "@/shared/api/loadErrors";
import { describeError } from "@/shared/api/problem";
import type { AppealKind, AppealOptionsDto, UserLookupItemDto } from "@/shared/api/schema";
import { appealKindNames, appealWayNames } from "@/shared/i18n/display";
import { kyivDay } from "@/shared/i18n/format";
import { dayAfter } from "@/shared/lib/deadlines";
import { useUnsavedChanges } from "@/shared/lib/unsavedChanges";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { Checkbox } from "@/shared/ui/Checkbox";
import { DatePicker } from "@/shared/ui/DatePicker";
import { Field } from "@/shared/ui/Field";
import { PageHeader } from "@/shared/ui/PageHeader";
import { Select } from "@/shared/ui/Select";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { Textarea } from "@/shared/ui/Textarea";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { nonWorkingDaysQuery } from "@/features/appeals/api/appealCatalogsApi";
import { appealOptionsQuery, appealsApi, refreshAppeals, type AppealTerms } from "@/features/appeals/api/appealsApi";
import { AppealFormCheck } from "@/features/appeals/components/AppealFormCheck";
import styles from "@/features/appeals/components/appeals.module.css";
import { DeadlinePreview } from "@/features/appeals/components/DeadlinePreview";
import { DuplicateNotice } from "@/features/appeals/components/DuplicateNotice";
import { ExecutorField } from "@/features/appeals/components/ExecutorField";
import { PreviousAppealField, type PreviousAppeal } from "@/features/appeals/components/PreviousAppealField";
import { appealKinds, appealWays, isDayOff, maxDaysBefore, mayHaveComeOn, timeOf, type FormGap } from "@/features/appeals/lib/appeals";

/** The longest texts of an appeal (match the constants of Appeal). */
const longest = {
    name: 200,
    address: 500,
    phone: 50,
    email: 256,
    category: 200,
    body: 300,
    number: 100,
    subject: 300,
    summary: 4000,
} as const;

/**
 * Registers a citizen's appeal.
 * @returns The page.
 */
export function AppealRegistrationPage() {
    const { t } = useLingui();
    const options = useQuery(appealOptionsQuery);
    const title = t`Нове звернення громадянина`;
    if (options.isPending) {
        return <SkeletonPage variant="form" />;
    }

    return (
        <>
            <PageHeader
                width="form"
                title={title}
                subtitle={t`Після реєстрації звернення отримає індекс, а кабінет стежитиме за строком.`}
                breadcrumbs={[{ text: t`Звернення громадян`, to: "/appeals" }, { text: title }]}
            />
            {options.data && <RegistrationForm options={options.data} />}
        </>
    );
}

/**
 * The form. The kind comes first: the other fields and the deadline follow from it.
 * @param props What the form offers.
 * @returns The form.
 */
function RegistrationForm({ options }: { readonly options: AppealOptionsDto }) {
    const { t } = useLingui();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const leaving = useRef(false);
    const today = kyivDay(new Date());
    const [executor, setExecutor] = useState<UserLookupItemDto | null>(null);
    const [previous, setPrevious] = useState<PreviousAppeal | null>(null);
    const [gaps, setGaps] = useState<readonly FormGap[]>([]);
    const [returns, setReturns] = useState(false);
    const daysOff = useQuery(nonWorkingDaysQuery);
    const [compared, setCompared] = useState({ applicantName: "", subject: "" });
    /** Whether the answer to a registration was lost: the appeal may be in the journal already. */
    const [unsure, setUnsure] = useState(false);
    const onlyUnit = options.registrationUnits.length === 1 ? options.registrationUnits[0]?.id : undefined;

    const schema = z
        .object({
            kind: z.enum(["Proposal", "Statement", "Complaint", "InformationRequest"]),
            way: z.enum(["InPerson", "Post", "Email", "Phone", "Electronic", "Forwarded"]),
            forwardedBy: z.string().trim().max(longest.body),
            forwardedNumber: z.string().trim().max(longest.number),
            receivedOn: z
                .string()
                .refine((day) => mayHaveComeOn(day, today), t`Вкажіть день надходження: не пізніше сьогодні й не раніше, ніж рік тому.`),
            receivedTime: z.string(),
            isSimple: z.boolean(),
            isUrgent: z.boolean(),
            isCollective: z.boolean(),
            isRepeated: z.boolean(),
            isAnonymous: z.boolean(),
            subject: z
                .string()
                .trim()
                .min(1, t`Вкажіть короткий зміст звернення.`)
                .max(longest.subject),
            summary: z.string().trim().max(longest.summary),
            topicId: z.string(),
            applicantName: z.string().trim().max(longest.name),
            applicantAddress: z.string().trim().max(longest.address),
            applicantPhone: z.string().trim().max(longest.phone),
            applicantEmail: z.string().trim().max(longest.email),
            socialCategory: z.string().trim().max(longest.category),
            registrationUnitId: z.string().min(1, t`Оберіть підрозділ.`),
            responsibleUnitId: z.string(),
            isControlled: z.boolean(),
        })
        .superRefine((values, context) => {
            if (values.way === "Forwarded" && values.forwardedBy === "") {
                context.addIssue({ code: "custom", path: ["forwardedBy"], message: t`Вкажіть, хто переслав звернення.` });
            }

            if (values.kind === "InformationRequest" && values.isUrgent && values.receivedTime === "") {
                context.addIssue({
                    code: "custom",
                    path: ["receivedTime"],
                    message: t`Вкажіть час: строк термінового запиту рахується в годинах.`,
                });
            }

            if (!values.isAnonymous && values.applicantName === "") {
                context.addIssue({
                    code: "custom",
                    path: ["applicantName"],
                    message: t`Вкажіть ім'я заявника або позначте, що звернення без підпису.`,
                });
            }
        });

    const { register, control, handleSubmit, formState, getValues } = useForm<z.input<typeof schema>>({
        resolver: zodResolver(schema),
        defaultValues: {
            kind: "Statement",
            way: "Post",
            forwardedBy: "",
            forwardedNumber: "",
            receivedOn: today,
            receivedTime: "",
            isSimple: false,
            isUrgent: false,
            isCollective: false,
            isRepeated: false,
            isAnonymous: false,
            subject: "",
            summary: "",
            topicId: "",
            applicantName: "",
            applicantAddress: "",
            applicantPhone: "",
            applicantEmail: "",
            socialCategory: "",
            registrationUnitId: onlyUnit ?? "",
            responsibleUnitId: "",
            isControlled: false,
        },
    });
    const [kind, way, receivedOn, receivedTime, isSimple, isUrgent, isAnonymous] = useWatch({
        control,
        name: ["kind", "way", "receivedOn", "receivedTime", "isSimple", "isUrgent", "isAnonymous"],
    });
    const isRequest = kind === "InformationRequest";
    const { errors, isDirty, isSubmitting } = formState;
    const isTouched = isDirty || executor !== null || previous !== null || gaps.length > 0;
    useUnsavedChanges(() => !leaving.current && isTouched);

    /**
     * Looks for the same appeal of the same applicant once both texts are typed.
     */
    function compare(): void {
        const { applicantName, subject } = getValues();
        setCompared({ applicantName: applicantName.trim(), subject: subject.trim() });
    }

    /**
     * Registers the appeal.
     * @param values The form values.
     */
    async function save(values: z.infer<typeof schema>): Promise<void> {
        const isForwarded = values.way === "Forwarded";
        const isInformation = values.kind === "InformationRequest";
        const isNamed = !values.isAnonymous;
        try {
            const id = await appealsApi.register({
                kind: values.kind,
                way: values.way,
                receivedOn: values.receivedOn,
                receivedTime: isInformation ? timeOf(values.receivedTime) : null,
                isSimple: !isInformation && values.isSimple,
                isUrgent: isInformation && values.isUrgent,
                isCollective: values.isCollective,
                isRepeated: values.isRepeated,
                isAnonymous: values.isAnonymous,
                applicantName: isNamed ? values.applicantName : null,
                applicantAddress: (isNamed && values.applicantAddress) || null,
                applicantPhone: (isNamed && values.applicantPhone) || null,
                applicantEmail: (isNamed && values.applicantEmail) || null,
                socialCategory: (isNamed && values.socialCategory) || null,
                forwardedBy: isForwarded ? values.forwardedBy : null,
                forwardedNumber: (isForwarded && values.forwardedNumber) || null,
                subject: values.subject,
                summary: values.summary || null,
                topicId: values.topicId || null,
                registrationUnitId: values.registrationUnitId,
                responsibleUnitId: (isNamed && values.responsibleUnitId) || null,
                executorId: isNamed ? (executor?.id ?? null) : null,
                isControlled: isNamed && values.isControlled,
                previousAppealId: isNamed ? (previous?.id ?? null) : null,
                returnPlanned: isNamed && !isInformation && returns && gaps.length > 0 ? "Improper" : null,
            });
            leaving.current = true;
            await refreshAppeals(queryClient);
            toast(t`Звернення зареєстровано`);
            await navigate(`/appeals/${id}`, { replace: true });
        } catch (failure) {
            if (mayHaveBeenMade(failure)) {
                // Registering again would make a second record: the similar appeals and the register are read anew first.
                setUnsure(true);
                compare();
                void refreshAppeals(queryClient);
                toast(t`Відповіді не надійшло. Звернення могло зареєструватися.`, { tone: "error" });
                return;
            }

            toast(describeError(failure, t`Не вдалося зареєструвати звернення. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    return (
        <form className={layout.stackLg} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
            <Card title={t({ message: "Звернення", context: "appeal" })}>
                <div className={styles.formGrid}>
                    <Field label={t`Вид звернення`} required>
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
                                        options={appealKinds.map((item) => ({ value: item, label: t(appealKindNames[item]) }))}
                                    />
                                )}
                            />
                        )}
                    </Field>
                    <Field label={t`Спосіб надходження`} required>
                        {(ids) => (
                            <Controller
                                control={control}
                                name="way"
                                render={({ field }) => (
                                    <Select
                                        {...ids}
                                        ref={field.ref}
                                        value={field.value}
                                        onChange={field.onChange}
                                        onBlur={field.onBlur}
                                        options={appealWays.map((item) => ({ value: item, label: t(appealWayNames[item]) }))}
                                    />
                                )}
                            />
                        )}
                    </Field>
                    {way === "Forwarded" && (
                        <>
                            <Field label={t`Хто переслав`} required error={errors.forwardedBy?.message}>
                                {(ids) => <TextInput {...ids} {...register("forwardedBy")} maxLength={longest.body} autoComplete="off" />}
                            </Field>
                            <Field label={t`Номер супровідного листа`} error={errors.forwardedNumber?.message}>
                                {(ids) => (
                                    <TextInput {...ids} {...register("forwardedNumber")} maxLength={longest.number} autoComplete="off" />
                                )}
                            </Field>
                        </>
                    )}
                    <Field
                        label={t`День надходження`}
                        required
                        hint={
                            isDayOff(receivedOn, daysOff.data ?? [])
                                ? t`Це неробочий день. Вкажіть день, коли звернення справді надійшло: кабінет рахує строк від нього.`
                                : undefined
                        }
                        error={errors.receivedOn?.message}
                    >
                        {(ids) => (
                            <Controller
                                control={control}
                                name="receivedOn"
                                render={({ field }) => (
                                    <DatePicker
                                        {...ids}
                                        value={field.value}
                                        min={dayAfter(today, -maxDaysBefore)}
                                        max={today}
                                        onChange={field.onChange}
                                    />
                                )}
                            />
                        )}
                    </Field>
                    {isRequest && (
                        <Field label={t`Час надходження`} required={isUrgent} error={errors.receivedTime?.message}>
                            {(ids) => <TextInput {...ids} {...register("receivedTime")} type="time" />}
                        </Field>
                    )}
                    <Field
                        label={t({ message: "Короткий зміст", context: "appeal" })}
                        required
                        hint={t`Не пишіть тут персональних даних: короткий зміст залишиться у звітах і після їх видалення.`}
                        error={errors.subject?.message}
                        className={styles.full}
                    >
                        {(ids) => (
                            <TextInput
                                {...ids}
                                {...register("subject", { onBlur: compare })}
                                maxLength={longest.subject}
                                autoComplete="off"
                            />
                        )}
                    </Field>
                    <Field label={t`Зміст звернення`} error={errors.summary?.message} className={styles.full}>
                        {(ids) => <Textarea {...ids} {...register("summary")} maxLength={longest.summary} rows={4} />}
                    </Field>
                    <Field label={t({ message: "Тема", context: "appeal" })}>
                        {(ids) => (
                            <Controller
                                control={control}
                                name="topicId"
                                render={({ field }) => (
                                    <Select
                                        {...ids}
                                        ref={field.ref}
                                        value={field.value}
                                        onChange={field.onChange}
                                        onBlur={field.onBlur}
                                        options={[
                                            { value: "", label: t`Без теми` },
                                            ...options.topics
                                                .filter((topic) => topic.isActive)
                                                .map((topic) => ({ value: topic.id, label: topic.name })),
                                        ]}
                                    />
                                )}
                            />
                        )}
                    </Field>
                    <div className={[layout.stackSm, styles.full].join(" ")}>
                        {isRequest ? (
                            <Checkbox
                                {...register("isUrgent")}
                                hint={t`Інформація стосується життя чи свободи людини, довкілля, аварії або іншої загрози. Строк — 48 годин.`}
                            >
                                {t`Терміновий запит`}
                            </Checkbox>
                        ) : (
                            <Checkbox {...register("isSimple")} hint={t`Строк скорочується з місяця до 15 днів.`}>
                                {t`Не потребує додаткового вивчення`}
                            </Checkbox>
                        )}
                        <Checkbox {...register("isCollective")}>{t`Колективне звернення`}</Checkbox>
                        <Checkbox {...register("isRepeated")}>{t`Повторне звернення`}</Checkbox>
                        <Checkbox
                            {...register("isAnonymous")}
                            hint={t`Без імені або без підпису. Таке звернення реєструється, але не розглядається.`}
                        >
                            {t`Звернення без підпису`}
                        </Checkbox>
                    </div>
                    <div className={styles.full}>
                        {isAnonymous ? (
                            <Alert title={t`Звернення не розглядатиметься`}>
                                {t`Після реєстрації воно одразу отримає статус «Не розглядається», виконавця не призначають.`}
                            </Alert>
                        ) : (
                            <DeadlinePreview terms={termsOf({ kind, receivedOn, receivedTime, isSimple, isUrgent }, today)} />
                        )}
                    </div>
                </div>
            </Card>
            {!isAnonymous && (
                <Card title={t`Заявник`} subtitle={t`Ці дані побачать ті, хто працює зі зверненням, і відповідальний підрозділ.`}>
                    <div className={styles.formGrid}>
                        <Field label={t`ПІБ заявника`} required error={errors.applicantName?.message} className={styles.full}>
                            {(ids) => (
                                <TextInput
                                    {...ids}
                                    {...register("applicantName", { onBlur: compare })}
                                    maxLength={longest.name}
                                    autoComplete="off"
                                />
                            )}
                        </Field>
                        <div className={styles.full}>
                            <DuplicateNotice
                                applicantName={compared.applicantName}
                                subject={compared.subject}
                                previousId={previous?.id ?? null}
                                onPrevious={setPrevious}
                            />
                        </div>
                        <div className={styles.full}>
                            <PreviousAppealField
                                appeal={previous}
                                onAppeal={setPrevious}
                                hint={t`Якщо це виправлене або повторне звернення. Щонайменше два символи індексу, змісту чи імені.`}
                            />
                        </div>
                        <Field label={t`Адреса`} error={errors.applicantAddress?.message} className={styles.full}>
                            {(ids) => (
                                <TextInput {...ids} {...register("applicantAddress")} maxLength={longest.address} autoComplete="off" />
                            )}
                        </Field>
                        <Field label={t`Телефон`} error={errors.applicantPhone?.message}>
                            {(ids) => (
                                <TextInput
                                    {...ids}
                                    {...register("applicantPhone")}
                                    type="tel"
                                    maxLength={longest.phone}
                                    autoComplete="off"
                                />
                            )}
                        </Field>
                        <Field label={t`Електронна пошта`} error={errors.applicantEmail?.message}>
                            {(ids) => (
                                <TextInput
                                    {...ids}
                                    {...register("applicantEmail")}
                                    inputMode="email"
                                    maxLength={longest.email}
                                    autoComplete="off"
                                />
                            )}
                        </Field>
                        <Field
                            label={t`Соціальна категорія`}
                            hint={t`Лише якщо вона потрібна для розгляду або звітності.`}
                            error={errors.socialCategory?.message}
                        >
                            {(ids) => (
                                <TextInput {...ids} {...register("socialCategory")} maxLength={longest.category} autoComplete="off" />
                            )}
                        </Field>
                    </div>
                </Card>
            )}
            {!isAnonymous && !isRequest && <AppealFormCheck gaps={gaps} onGaps={setGaps} returns={returns} onReturns={setReturns} />}
            <Card title={t`Розгляд`}>
                <div className={styles.formGrid}>
                    <Field label={t`Підрозділ реєстрації`} required error={errors.registrationUnitId?.message}>
                        {(ids) => (
                            <Controller
                                control={control}
                                name="registrationUnitId"
                                render={({ field }) => (
                                    <Select
                                        {...ids}
                                        ref={field.ref}
                                        value={field.value}
                                        onChange={field.onChange}
                                        onBlur={field.onBlur}
                                        placeholder={t`Оберіть підрозділ`}
                                        options={options.registrationUnits.map((unit) => ({
                                            value: unit.id,
                                            label: unit.name,
                                            depth: unit.depth,
                                        }))}
                                    />
                                )}
                            />
                        )}
                    </Field>
                    {!isAnonymous && (
                        <>
                            <Field label={t`Відповідальний підрозділ`}>
                                {(ids) => (
                                    <Controller
                                        control={control}
                                        name="responsibleUnitId"
                                        render={({ field }) => (
                                            <Select
                                                {...ids}
                                                ref={field.ref}
                                                value={field.value}
                                                onChange={field.onChange}
                                                onBlur={field.onBlur}
                                                options={[
                                                    { value: "", label: t`Той самий, що реєструє` },
                                                    ...options.responsibleUnits.map((unit) => ({
                                                        value: unit.id,
                                                        label: unit.name,
                                                        depth: unit.depth,
                                                    })),
                                                ]}
                                            />
                                        )}
                                    />
                                )}
                            </Field>
                            <div className={styles.full}>
                                <ExecutorField person={executor} onPerson={setExecutor} />
                            </div>
                            <div className={styles.full}>
                                <Checkbox {...register("isControlled")} hint={t`Звернення буде у списку «На контролі».`}>
                                    {t`Взяти на контроль`}
                                </Checkbox>
                            </div>
                        </>
                    )}
                </div>
            </Card>
            {unsure && (
                <Alert title={t`Звернення могло вже зареєструватися`}>
                    <p>{t`Зв'язок перервався до відповіді сервера. Знайдіть звернення в переліку й реєструйте ще раз, лише якщо його там немає.`}</p>
                    <Link className={layout.link} to="/appeals" target="_blank" rel="noreferrer">
                        {t`Відкрити перелік звернень`}
                    </Link>
                </Alert>
            )}
            <div className={layout.cluster}>
                <Button type="submit" icon={Save} busy={isSubmitting}>
                    {t`Зареєструвати звернення`}
                </Button>
                <ButtonLink to="/appeals" variant="secondary">
                    {t`Скасувати`}
                </ButtonLink>
            </div>
        </form>
    );
}

/**
 * What decides the deadline of the form's appeal.
 * @param values The fields.
 * @param today Today in Kyiv.
 * @returns The terms, or null while the form does not say enough.
 */
function termsOf(
    values: {
        readonly kind: AppealKind;
        readonly receivedOn: string;
        readonly receivedTime: string;
        readonly isSimple: boolean;
        readonly isUrgent: boolean;
    },
    today: string,
): AppealTerms | null {
    const isRequest = values.kind === "InformationRequest";
    const isUrgent = isRequest && values.isUrgent;
    const time = isUrgent ? timeOf(values.receivedTime) : null;
    if (!mayHaveComeOn(values.receivedOn, today) || (isUrgent && time === null)) {
        return null;
    }

    return {
        kind: values.kind,
        receivedOn: values.receivedOn,
        receivedTime: time ?? undefined,
        isSimple: !isRequest && values.isSimple,
        isUrgent,
    };
}
