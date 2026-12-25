import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { CalendarClock } from "lucide-react";
import { Controller, useForm, useWatch } from "react-hook-form";
import { z } from "zod";
import { kyivDay } from "@/shared/i18n/format";
import { dayAfter } from "@/shared/lib/deadlines";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { DatePicker } from "@/shared/ui/DatePicker";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Textarea } from "@/shared/ui/Textarea";
import { maxDaysAhead, maxReasonLength, resolutionsApi } from "@/features/documents/api/resolutionsApi";
import { useResolutionChange } from "@/features/documents/hooks/useResolutionChange";
import type { ResolutionChangeProps } from "./ResolutionAssigneesDialog";
import { ResolutionDueWay, WorkingDaysField, type DueWay } from "./ResolutionDueWay";

/**
 * Moves the last day of a resolution, or gives it one, with the reason its people are told.
 * @param props The props.
 * @returns The dialog.
 */
export function ResolutionDueDialog({ resolution, open, onClose }: ResolutionChangeProps) {
    const { t } = useLingui();
    const run = useResolutionChange();
    const today = kyivDay(new Date());
    const last = dayAfter(today, maxDaysAhead);
    const schema = z
        .object({
            way: z.enum(["day", "workingDays"]),
            day: z.string(),
            workingDays: z.number().optional(),
            reason: z
                .string()
                .trim()
                .min(1, t`Вкажіть причину: її побачать виконавці.`)
                .max(maxReasonLength, t`Причина не може бути довшою за ${maxReasonLength} символів.`),
        })
        .superRefine((form, context) => {
            if (form.way === "workingDays") {
                if (form.workingDays === undefined) {
                    context.addIssue({ code: "custom", path: ["workingDays"], message: t`Вкажіть кількість робочих днів.` });
                }

                return;
            }

            const problem = problemOf(form.day);
            if (problem) {
                context.addIssue({ code: "custom", path: ["day"], message: problem });
            }
        });
    const { control, register, handleSubmit, formState } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { way: "day" as DueWay, day: "", reason: "" },
    });
    const way = useWatch({ control, name: "way" });

    /**
     * Tells what is wrong with a chosen day.
     * @param day The day.
     * @returns The message, or null for a day that may be saved.
     */
    function problemOf(day: string): string | null {
        if (day === "") {
            return t`Оберіть новий строк.`;
        }

        if (day < today || day > last) {
            return t`Оберіть день від сьогодні, щонайбільше на рік уперед.`;
        }

        return day === resolution.dueOn ? t`Доручення вже має такий строк. Оберіть інший день.` : null;
    }

    /**
     * Saves the day.
     * @param form The form values.
     */
    async function save(form: z.infer<typeof schema>): Promise<void> {
        const due =
            form.way === "workingDays" && form.workingDays !== undefined ? { day: null, workingDays: form.workingDays } : { day: form.day };
        const outcome = await run(
            () => resolutionsApi.moveDue(resolution.id, due, form.reason, resolution.revision),
            t`Строк доручення змінено`,
        );
        if (outcome !== "failed") {
            onClose();
        }
    }

    return (
        <Dialog
            open={open}
            onClose={onClose}
            locked={formState.isSubmitting}
            title={resolution.dueOn ? t`Змінити строк доручення?` : t`Встановити строк доручення?`}
            description={t`Виконавці отримають сповіщення з новим строком і причиною.`}
        >
            <form className={layout.stack} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
                <Controller
                    control={control}
                    name="way"
                    render={({ field }) => <ResolutionDueWay value={field.value} onChange={field.onChange} />}
                />
                {way === "workingDays" ? (
                    <Controller
                        control={control}
                        name="workingDays"
                        render={({ field, fieldState }) => (
                            <WorkingDaysField value={field.value} onChange={field.onChange} error={fieldState.error?.message} />
                        )}
                    />
                ) : (
                    <Field label={t`Новий строк`} required error={formState.errors.day?.message}>
                        {(ids) => (
                            <Controller
                                control={control}
                                name="day"
                                render={({ field }) => (
                                    <DatePicker {...ids} value={field.value} min={today} max={last} onChange={field.onChange} />
                                )}
                            />
                        )}
                    </Field>
                )}
                <Field label={t`Причина`} required error={formState.errors.reason?.message}>
                    {(ids) => <Textarea {...ids} {...register("reason")} maxLength={maxReasonLength} />}
                </Field>
                <DialogActions>
                    <Button variant="secondary" disabled={formState.isSubmitting} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" icon={CalendarClock} busy={formState.isSubmitting}>
                        {t`Зберегти строк`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
