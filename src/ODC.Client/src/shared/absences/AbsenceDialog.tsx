import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { CalendarPlus } from "lucide-react";
import { useRef, useState } from "react";
import { Controller, useForm, useWatch } from "react-hook-form";
import { z } from "zod";
import { describeError } from "@/shared/api/problem";
import type { UserLookupItemDto } from "@/shared/api/schema";
import { kyivDay } from "@/shared/i18n/format";
import { dayAfter } from "@/shared/lib/deadlines";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { DatePicker } from "@/shared/ui/DatePicker";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { PersonSearch } from "@/shared/ui/PersonSearch";
import { Textarea } from "@/shared/ui/Textarea";
import { toast } from "@/shared/ui/Toast";
import { absencesApi, absencesQuery, maxAbsenceDays, maxNoteLength, substitutesQuery } from "./absencesApi";
import styles from "./AbsencesCard.module.css";

/**
 * Props of {@link AbsenceDialog}.
 */
export interface AbsenceDialogProps {
    /** Who will be away. */
    readonly memberId: string;
    /** Whether it is the user. */
    readonly own: boolean;
    /** Whether the dialog is shown. */
    readonly open: boolean;
    /** Called when it is to close. */
    readonly onClose: () => void;
}

/**
 * Asks when a person is away, who stands in and, if one wishes, why.
 * @param props The props.
 * @returns The dialog.
 */
export function AbsenceDialog({ memberId, own, open, onClose }: AbsenceDialogProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const days = useRef<HTMLDivElement>(null);
    const picker = useRef<HTMLDivElement>(null);
    const [term, setTerm] = useState("");
    const [substitute, setSubstitute] = useState<UserLookupItemDto | null>(null);
    const [refused, setRefused] = useState<string | null>(null);
    const found = useQuery(substitutesQuery(memberId, term));
    const today = kyivDay(new Date());
    const latest = dayAfter(today, maxAbsenceDays);
    const schema = z
        .object({
            startsOn: z
                .string()
                .min(1, t`Оберіть перший день.`)
                .refine((day) => !day || (day >= today && day <= latest), t`Оберіть день від сьогодні, щонайбільше на рік уперед.`),
            endsOn: z.string().min(1, t`Оберіть останній день.`),
            substituteId: z.string().min(1, t`Оберіть, хто заступатиме.`),
            note: z
                .string()
                .trim()
                .max(maxNoteLength, t`Примітка не може бути довшою за ${maxNoteLength} символів.`),
        })
        .refine(({ startsOn, endsOn }) => !startsOn || !endsOn || endsOn >= startsOn, {
            path: ["endsOn"],
            message: t`Останній день не може бути раніше за перший.`,
        })
        .refine(({ startsOn, endsOn }) => !startsOn || !endsOn || endsOn < dayAfter(startsOn, maxAbsenceDays), {
            path: ["endsOn"],
            message: t`Відсутність може тривати щонайбільше ${maxAbsenceDays} днів.`,
        });
    const { control, register, handleSubmit, formState, setValue } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { startsOn: "", endsOn: "", substituteId: "", note: "" },
    });
    const { errors, isSubmitting } = formState;
    const startsOn = useWatch({ control, name: "startsOn" });

    /**
     * Keeps the chosen person in the form.
     * @param person The person, or null.
     */
    function choose(person: UserLookupItemDto | null): void {
        setSubstitute(person);
        setValue("substituteId", person?.id ?? "", { shouldValidate: formState.isSubmitted });
    }

    /**
     * Records the absence.
     * @param form The form values.
     */
    async function save(form: z.infer<typeof schema>): Promise<void> {
        setRefused(null);
        try {
            await absencesApi.record(memberId, { ...form, note: form.note || null });
        } catch (failure) {
            setRefused(describeError(failure, t`Не вдалося записати відсутність. Спробуйте ще раз.`));
            return;
        }

        onClose();
        toast(t`Відсутність записано`);
        await queryClient.invalidateQueries({ queryKey: absencesQuery(memberId).queryKey });
    }

    return (
        <Dialog
            open={open}
            onClose={onClose}
            locked={isSubmitting}
            title={t`Записати відсутність`}
            description={
                own
                    ? t`Документи, які чекають на Вас, отримає і заступник. Ви теж зможете діяти: зараховується перша дія.`
                    : t`Документи, які чекають на людину, отримає і заступник. Вона теж зможе діяти: зараховується перша дія.`
            }
        >
            <form
                className={layout.stack}
                noValidate
                onSubmit={(event) =>
                    void handleSubmit(save, (invalid) => {
                        // Neither the days nor the search gives the form an element to lead the focus to.
                        requestAnimationFrame(() => {
                            const first =
                                days.current?.querySelector<HTMLElement>('[aria-invalid="true"]') ??
                                (invalid.substituteId && picker.current?.querySelector("input"));
                            if (first) {
                                first.focus();
                            }
                        });
                    })(event)
                }
            >
                <div ref={days} className={styles.days}>
                    <Field label={t`Перший день`} required error={errors.startsOn?.message}>
                        {(ids) => (
                            <Controller
                                control={control}
                                name="startsOn"
                                render={({ field }) => (
                                    <DatePicker {...ids} value={field.value} min={today} max={latest} onChange={field.onChange} />
                                )}
                            />
                        )}
                    </Field>
                    <Field label={t`Останній день`} required error={errors.endsOn?.message}>
                        {(ids) => (
                            <Controller
                                control={control}
                                name="endsOn"
                                render={({ field }) => (
                                    <DatePicker
                                        {...ids}
                                        value={field.value}
                                        min={startsOn || today}
                                        max={dayAfter(startsOn || latest, maxAbsenceDays - 1)}
                                        onChange={field.onChange}
                                    />
                                )}
                            />
                        )}
                    </Field>
                </div>
                <PersonSearch
                    ref={picker}
                    label={t`Заступник`}
                    required
                    hint={t`Людина з Вашої організації, яка має такі самі права на документи.`}
                    error={errors.substituteId?.message}
                    term={term}
                    onTerm={setTerm}
                    found={found.data}
                    person={substitute}
                    onPerson={choose}
                />
                <Field label={t`Примітка`} hint={t`Необов'язково. Заступник її не побачить.`} error={errors.note?.message}>
                    {(ids) => <Textarea {...ids} {...register("note")} rows={2} maxLength={maxNoteLength} />}
                </Field>
                {refused && <Alert tone="danger">{refused}</Alert>}
                <DialogActions>
                    <Button variant="secondary" disabled={isSubmitting} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" icon={CalendarPlus} busy={isSubmitting}>
                        {t`Записати`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
