import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { CalendarClock } from "lucide-react";
import { Controller, useForm } from "react-hook-form";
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
    const schema = z.object({
        day: z
            .string()
            .min(1, t`Оберіть новий строк.`)
            .refine((day) => day >= today && day <= last, t`Оберіть день від сьогодні, щонайбільше на рік уперед.`)
            .refine((day) => day !== resolution.dueOn, t`Доручення вже має такий строк. Оберіть інший день.`),
        reason: z
            .string()
            .trim()
            .min(1, t`Вкажіть причину: її побачать виконавці.`)
            .max(maxReasonLength, t`Причина не може бути довшою за ${maxReasonLength} символів.`),
    });
    const { control, register, handleSubmit, formState } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { day: "", reason: "" },
    });

    /**
     * Saves the day.
     * @param form The form values.
     */
    async function save(form: z.infer<typeof schema>): Promise<void> {
        const outcome = await run(
            () => resolutionsApi.moveDue(resolution.id, form.day, form.reason, resolution.revision),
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
