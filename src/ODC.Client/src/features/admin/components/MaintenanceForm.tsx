import { zodResolver } from "@hookform/resolvers/zod";
import { plural } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { CalendarClock, Play, Save } from "lucide-react";
import { useEffect, useId, useRef, useState } from "react";
import { Controller, useForm, useWatch } from "react-hook-form";
import { z } from "zod";
import {
    maintenanceApi,
    openMaintenanceQuery,
    refreshMaintenance,
    type MaintenanceLimitsDto,
    type MaintenanceWindowDto,
} from "@/features/admin/api/maintenanceApi";
import styles from "@/features/admin/components/maintenance.module.css";
import { PlanSummary } from "@/features/admin/components/PlanSummary";
import {
    formOf,
    hasBegun,
    kyivMoment,
    messageLimit,
    momentsOf,
    planProblems,
    questionOf,
    requestOf,
    type PlanForm,
} from "@/features/admin/lib/maintenance";
import admin from "@/features/admin/pages/admin.module.css";
import { ApiError, describeError } from "@/shared/api/problem";
import { formatClock, formatDateTime, kyivDay } from "@/shared/i18n/format";
import { dayAfter } from "@/shared/lib/deadlines";
import { revealTop, useReveal } from "@/shared/lib/reveal";
import { useUnsavedChanges } from "@/shared/lib/unsavedChanges";
import { useMaintenance } from "@/shared/maintenance";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { Checkbox } from "@/shared/ui/Checkbox";
import { confirm } from "@/shared/ui/ConfirmHost";
import { DatePicker } from "@/shared/ui/DatePicker";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { Field } from "@/shared/ui/Field";
import { Segmented } from "@/shared/ui/Segmented";
import { Textarea } from "@/shared/ui/Textarea";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";

/** The milliseconds of a minute. */
const minute = 60_000;

/** The lengths of a window offered with one press, in minutes. */
const lengths = { half: 30, one: 60, two: 120, four: 240 } as const;

/** How long before the start the announcement may appear with one press, in minutes. */
const notices = { day: 24 * 60, threeDays: 3 * 24 * 60, week: 7 * 24 * 60 } as const;

/** The refusals after which the window on the page is no longer the one the form was about. */
const goneCodes: ReadonlySet<string> = new Set(["maintenance_exists", "maintenance_ended"]);

/**
 * Props of {@link MaintenanceForm}.
 */
export interface MaintenanceFormProps {
    /** The window to change; null to plan one. */
    readonly window: MaintenanceWindowDto | null;
    /** What the server allows; unknown until it is read. */
    readonly limits: MaintenanceLimitsDto | undefined;
    /** The server's time, moving. */
    readonly now: Date;
    /** Called when the form has done its work: saved, given up, or the window is another one by now. */
    readonly onClose: () => void;
}

/**
 * Sends a change and gives its failure back instead of throwing it.
 * @param work The change.
 * @returns The failure, or null after a success.
 */
async function failureOf(work: () => Promise<unknown>): Promise<{ readonly error: unknown } | null> {
    try {
        await work();
        return null;
    } catch (error) {
        return { error };
    }
}

/**
 * Tells whether the server refused because the window is not the one the form was about: it ended, is gone, or somebody
 * planned another one first.
 * @param error The failure.
 * @returns True when the form has nothing to save any more.
 */
function isGone(error: unknown): boolean {
    return error instanceof ApiError && (error.status === 404 || goneCodes.has(error.code));
}

/**
 * The form of a maintenance window: plans one, or changes the open one.
 * @param props The props.
 * @returns The form.
 */
export function MaintenanceForm({ window: opened, limits, now, onClose }: MaintenanceFormProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const { serverNow } = useMaintenance();
    // The state the person changes: a newer one that is read meanwhile never replaces it silently (the server compares the revision).
    const [base, setBase] = useState(opened);
    const [conflict, setConflict] = useState(false);
    const conflictPlace = useReveal(conflict);
    const place = useRef<HTMLDivElement>(null);
    const leaving = useRef(false);
    const summaryId = useId();
    const begun = base !== null && hasBegun(base, now);

    const schema = z
        .object({
            mode: z.enum(["ReadOnly", "Full"]),
            start: z.enum(["now", "later"]),
            startDay: z.string(),
            startTime: z.string(),
            endDay: z.string(),
            endTime: z.string(),
            announce: z.enum(["now", "later"]),
            announceDay: z.string(),
            announceTime: z.string(),
            endsAutomatically: z.boolean(),
            messageUk: z.string().trim().max(messageLimit),
            messageEn: z.string().trim().max(messageLimit),
        })
        .superRefine((values, context) => {
            for (const problem of planProblems(values, base, limits, serverNow())) {
                context.addIssue({ code: "custom", path: [problem.field], message: t(problem.message) });
            }
        });

    const { control, register, handleSubmit, getValues, setValue, setError, clearErrors, trigger, formState } = useForm<PlanForm>({
        resolver: zodResolver(schema),
        defaultValues: formOf(opened, now),
    });
    const { errors, isDirty, isSubmitting, isSubmitted } = formState;
    const values = useWatch({ control }) as PlanForm;
    useUnsavedChanges(() => !leaving.current && isDirty);

    // The form of a change opens under the plan: the focus and the page follow it there.
    const isChange = opened !== null;
    useEffect(() => {
        if (isChange) {
            place.current?.focus({ preventScroll: true });
            revealTop(place.current);
        }
    }, [isChange]);

    /**
     * Fills the day and the time of a moment.
     * @param name The first part of the names of the fields.
     * @param moment The moment.
     */
    function fill(name: "end" | "announce", moment: Date): void {
        const options = { shouldDirty: true, shouldValidate: isSubmitted };
        setValue(`${name}Day`, kyivDay(moment), options);
        setValue(`${name}Time`, formatClock(moment.toISOString()), options);
    }

    /**
     * Sets the planned end so long after the start; without a start asks for it.
     * @param minutes The length.
     */
    function endAfter(minutes: number): void {
        const { start } = momentsOf(getValues(), base, serverNow());
        if (start === null) {
            void trigger(["startDay", "startTime"], { shouldFocus: true });
            return;
        }

        // The fields hold no seconds: rounded up, so the window is never shorter than promised.
        fill("end", new Date(Math.ceil(start.getTime() / minute) * minute + minutes * minute));
    }

    /**
     * Sets the announcement so long before the start; without a start asks for it.
     * @param minutes How long before.
     */
    function announceBefore(minutes: number): void {
        const moment = serverNow();
        const { start } = momentsOf(getValues(), base, moment);
        if (start === null) {
            void trigger(["startDay", "startTime"], { shouldFocus: true });
            return;
        }

        const announced = new Date(start.getTime() - minutes * minute);
        if (announced <= moment) {
            setError("announceDay", { message: t`До початку лишилося менше часу. Оберіть «Одразу» або вкажіть інший день.` });
            return;
        }

        clearErrors("announceDay");
        fill("announce", announced);
    }

    /**
     * Goes on from the state somebody else saved meanwhile, with everything typed here.
     * @param known The window the form was about.
     */
    async function rebase(known: MaintenanceWindowDto): Promise<void> {
        await refreshMaintenance(queryClient);
        const latest = queryClient.getQueryData(openMaintenanceQuery.queryKey)?.items.find((item) => item.id === known.id && item.isOpen);
        if (latest === undefined) {
            toast(t`Це обслуговування вже завершено.`, { tone: "warning" });
            leaving.current = true;
            onClose();
            return;
        }

        setBase(latest);
        setConflict(true);
    }

    /**
     * Saves the plan, after a question when it stops everybody's work.
     * @param form The checked values.
     */
    async function save(form: PlanForm): Promise<void> {
        const question = questionOf(form, base, serverNow());
        if (
            question !== null &&
            !(await confirm({ title: t(question.title), text: t(question.text), confirmText: t(question.confirmText), danger: true }))
        ) {
            return;
        }

        const plan = requestOf(form, base, serverNow());
        const failure = await failureOf(() =>
            base === null ? maintenanceApi.schedule(plan) : maintenanceApi.change(base.id, base.revision, plan),
        );
        if (failure !== null) {
            if (base !== null && failure.error instanceof ApiError && failure.error.code === "concurrency") {
                await rebase(base);
                return;
            }

            toast(describeError(failure.error, t`Не вдалося зберегти обслуговування. Спробуйте ще раз.`), { tone: "error" });
            if (isGone(failure.error)) {
                leaving.current = true;
                await refreshMaintenance(queryClient);
                onClose();
            }

            return;
        }

        leaving.current = true;
        if (base !== null) {
            toast(t`Обслуговування змінено`);
        } else {
            toast(form.start === "now" ? t`Обслуговування розпочато` : t`Обслуговування заплановано`);
        }

        await refreshMaintenance(queryClient);
        onClose();
    }

    /**
     * Closes the form without saving; asks when something was typed.
     */
    async function giveUp(): Promise<void> {
        const isSure =
            !isDirty ||
            (await confirm({
                title: t`Вийти без збереження?`,
                text: t`Внесені зміни буде втрачено.`,
                confirmText: t`Вийти без збереження`,
                danger: true,
            }));
        if (isSure) {
            leaving.current = true;
            onClose();
        }
    }

    const today = kyivDay(now);
    const usedUk = values.messageUk.trim().length;
    const usedEn = values.messageEn.trim().length;
    const isNow = !begun && values.start === "now";
    // The latest day the calendar offers for the end; the exact moment is checked with the rest.
    const lastEndDay =
        limits && (begun || isNow || kyivMoment(values.startDay, "12:00") !== null)
            ? dayAfter(
                  begun ? kyivDay(new Date(base.startsAt)) : isNow ? today : values.startDay,
                  Math.ceil(limits.longestWindowHours / 24),
              )
            : undefined;

    return (
        <form
            className={layout.split}
            noValidate
            aria-label={isChange ? t`Зміна обслуговування` : t`Нове обслуговування`}
            onSubmit={(event) => void handleSubmit(save)(event)}
        >
            <div ref={place} className={[layout.stackLg, styles.place].join(" ")} tabIndex={-1}>
                {conflict && (
                    <div ref={conflictPlace}>
                        <Alert tone="danger" title={t`Обслуговування щойно змінив хтось інший`}>
                            {t`Вище показано чинний план, а введене Вами лишилося у формі. Перевірте його й збережіть ще раз.`}
                        </Alert>
                    </div>
                )}
                <Card title={t`Режим`}>
                    <Controller
                        control={control}
                        name="mode"
                        render={({ field }) => (
                            <Segmented
                                label={t`Режим`}
                                value={field.value}
                                onChange={field.onChange}
                                options={[
                                    {
                                        value: "ReadOnly",
                                        label: t({ message: "Лише читання", context: "maintenance" }),
                                        hint: t`Усе можна читати, завантажувати й перевіряти. Створювати, підписувати, надсилати чи змінювати нічого не можна.`,
                                    },
                                    {
                                        value: "Full",
                                        label: t({ message: "Повне закриття", context: "maintenance" }),
                                        hint: t`Кабінетом не користується ніхто, крім адміністраторів платформи, які ввімкнули обхід. Сторінка входу лишається.`,
                                    },
                                ]}
                            />
                        )}
                    />
                </Card>
                <Card
                    title={t({ message: "Початок", context: "maintenance" })}
                    subtitle={begun ? t`Обслуговування вже триває, тому його початок і попередження не змінюються.` : undefined}
                >
                    {begun ? (
                        <DescriptionList
                            items={[
                                [t({ message: "Початок", context: "maintenance" }), formatDateTime(base.startsAt)],
                                [t`Попередження показано з`, formatDateTime(base.announcedFrom)],
                            ]}
                        />
                    ) : (
                        <div className={layout.stack}>
                            <Controller
                                control={control}
                                name="start"
                                render={({ field }) => (
                                    <Segmented
                                        label={t`Коли почати`}
                                        value={field.value}
                                        onChange={field.onChange}
                                        options={[
                                            { value: "later", label: t`У визначений час` },
                                            { value: "now", label: t({ message: "Зараз", context: "maintenance" }) },
                                        ]}
                                    />
                                )}
                            />
                            {!isNow && (
                                <div className={admin.formGrid}>
                                    <Field label={t`День початку`} required error={errors.startDay?.message}>
                                        {(ids) => (
                                            <Controller
                                                control={control}
                                                name="startDay"
                                                render={({ field }) => (
                                                    <DatePicker
                                                        {...ids}
                                                        ref={field.ref}
                                                        value={field.value}
                                                        min={today}
                                                        max={limits && dayAfter(today, limits.longestNoticeDays)}
                                                        onChange={field.onChange}
                                                    />
                                                )}
                                            />
                                        )}
                                    </Field>
                                    <Field label={t`Час початку`} required hint={t`За київським часом.`} error={errors.startTime?.message}>
                                        {(ids) => <TextInput {...ids} {...register("startTime")} type="time" />}
                                    </Field>
                                    {limits && (
                                        <p className={[admin.full, layout.muted, layout.textSm].join(" ")}>
                                            {t`Запланувати можна не більше ніж на ${plural(limits.longestNoticeDays, { one: "# день", few: "# дні", many: "# днів", other: "# дня" })} наперед.`}
                                        </p>
                                    )}
                                </div>
                            )}
                        </div>
                    )}
                </Card>
                <Card title={t`Плановий кінець`}>
                    <div className={layout.stack}>
                        <div className={admin.formGrid}>
                            <Field label={t`День завершення`} required error={errors.endDay?.message}>
                                {(ids) => (
                                    <Controller
                                        control={control}
                                        name="endDay"
                                        render={({ field }) => (
                                            <DatePicker
                                                {...ids}
                                                ref={field.ref}
                                                value={field.value}
                                                min={today}
                                                max={lastEndDay}
                                                onChange={field.onChange}
                                            />
                                        )}
                                    />
                                )}
                            </Field>
                            <Field label={t`Час завершення`} required hint={t`За київським часом.`} error={errors.endTime?.message}>
                                {(ids) => <TextInput {...ids} {...register("endTime")} type="time" />}
                            </Field>
                        </div>
                        <div className={layout.cluster} role="group" aria-label={t`Тривалість від початку`}>
                            <Button variant="secondary" size="sm" onClick={() => endAfter(lengths.half)}>
                                {t`30 хв`}
                            </Button>
                            <Button variant="secondary" size="sm" onClick={() => endAfter(lengths.one)}>
                                {t`1 год`}
                            </Button>
                            <Button variant="secondary" size="sm" onClick={() => endAfter(lengths.two)}>
                                {t`2 год`}
                            </Button>
                            <Button variant="secondary" size="sm" onClick={() => endAfter(lengths.four)}>
                                {t`4 год`}
                            </Button>
                        </div>
                        {limits && (
                            <p className={[layout.muted, layout.textSm].join(" ")}>
                                {t`Обслуговування може тривати не довше ніж ${plural(limits.longestWindowHours, { one: "# годину", few: "# години", many: "# годин", other: "# години" })}.`}
                            </p>
                        )}
                        <Checkbox
                            {...register("endsAutomatically")}
                            hint={t`Якщо не позначити, обслуговування завершує людина: воно триватиме, навіть якщо роботи затягнуться.`}
                        >
                            {t`Завершити автоматично в плановий час`}
                        </Checkbox>
                    </div>
                </Card>
                {!begun && !isNow && (
                    <Card title={t`Попередження`} subtitle={t`Смуга з часом обслуговування, яку бачать усі до його початку.`}>
                        <div className={layout.stack}>
                            <Controller
                                control={control}
                                name="announce"
                                render={({ field }) => (
                                    <Segmented
                                        label={t`Коли попередити`}
                                        value={field.value}
                                        onChange={field.onChange}
                                        options={[
                                            { value: "now", label: t({ message: "Одразу", context: "maintenance" }) },
                                            { value: "later", label: t`Пізніше, до початку` },
                                        ]}
                                    />
                                )}
                            />
                            {values.announce === "later" && (
                                <>
                                    <div className={admin.formGrid}>
                                        <Field label={t`День попередження`} required error={errors.announceDay?.message}>
                                            {(ids) => (
                                                <Controller
                                                    control={control}
                                                    name="announceDay"
                                                    render={({ field }) => (
                                                        <DatePicker
                                                            {...ids}
                                                            ref={field.ref}
                                                            value={field.value}
                                                            min={today}
                                                            max={values.startDay || undefined}
                                                            onChange={(value) => {
                                                                clearErrors("announceDay");
                                                                field.onChange(value);
                                                            }}
                                                        />
                                                    )}
                                                />
                                            )}
                                        </Field>
                                        <Field
                                            label={t`Час попередження`}
                                            required
                                            hint={t`За київським часом.`}
                                            error={errors.announceTime?.message}
                                        >
                                            {(ids) => <TextInput {...ids} {...register("announceTime")} type="time" />}
                                        </Field>
                                    </div>
                                    <div className={layout.cluster} role="group" aria-label={t`За скільки часу до початку`}>
                                        <Button variant="secondary" size="sm" onClick={() => announceBefore(notices.day)}>
                                            {t`За 24 год`}
                                        </Button>
                                        <Button variant="secondary" size="sm" onClick={() => announceBefore(notices.threeDays)}>
                                            {t`За 3 дні`}
                                        </Button>
                                        <Button variant="secondary" size="sm" onClick={() => announceBefore(notices.week)}>
                                            {t`За тиждень`}
                                        </Button>
                                    </div>
                                </>
                            )}
                        </div>
                    </Card>
                )}
                <Card
                    title={t`Повідомлення для людей`}
                    subtitle={t`Його прочитає кожен, хто відкриє кабінет, навіть без входу. Не пишіть імен і технічних подробиць.`}
                >
                    <div className={layout.stack}>
                        <Field
                            label={t`Повідомлення українською`}
                            hint={t`Якщо не заповнити, люди побачать стандартний текст. Символів: ${usedUk} з ${messageLimit}.`}
                            error={errors.messageUk?.message}
                        >
                            {(ids) => <Textarea {...ids} {...register("messageUk")} maxLength={messageLimit} rows={3} />}
                        </Field>
                        <Field
                            label={t`Повідомлення англійською`}
                            hint={t`Для тих, хто користується кабінетом англійською. Символів: ${usedEn} з ${messageLimit}.`}
                            error={errors.messageEn?.message}
                        >
                            {(ids) => <Textarea {...ids} {...register("messageEn")} lang="en" maxLength={messageLimit} rows={3} />}
                        </Field>
                    </div>
                </Card>
            </div>
            <Card title={t`Що станеться`} className={admin.side}>
                <div className={layout.stack}>
                    <PlanSummary id={summaryId} form={values} base={base} now={now} />
                    <Button
                        type="submit"
                        block
                        icon={isChange ? Save : isNow ? Play : CalendarClock}
                        busy={isSubmitting}
                        aria-describedby={summaryId}
                    >
                        {isChange ? t`Зберегти зміни` : isNow ? t`Почати обслуговування` : t`Запланувати обслуговування`}
                    </Button>
                    {isChange && (
                        <Button variant="secondary" block disabled={isSubmitting} onClick={() => void giveUp()}>
                            {t`Не змінювати`}
                        </Button>
                    )}
                </div>
            </Card>
        </form>
    );
}
