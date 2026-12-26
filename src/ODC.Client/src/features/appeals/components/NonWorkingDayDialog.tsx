import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { Save } from "lucide-react";
import { Controller, useForm } from "react-hook-form";
import { z } from "zod";
import { ApiError, describeError } from "@/shared/api/problem";
import type { NonWorkingDayDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { DatePicker } from "@/shared/ui/DatePicker";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { nonWorkingDaysApi } from "@/features/appeals/api/appealCatalogsApi";
import { refreshAppeals } from "@/features/appeals/api/appealsApi";

/** The longest name of a day (matches NonWorkingDay.NameMaxLength). */
const maxName = 150;

/**
 * Props of {@link NonWorkingDayDialog}.
 */
export interface NonWorkingDayDialogProps {
    /** The day; null for a new one. */
    readonly day: NonWorkingDayDto | null;
    /** Whether the dialog is shown. */
    readonly open: boolean;
    /** Closes it. */
    readonly onClose: () => void;
}

/**
 * Adds a non-working day or changes one.
 * @param props The props.
 * @returns The dialog.
 */
export function NonWorkingDayDialog({ day, open, onClose }: NonWorkingDayDialogProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const schema = z.object({
        day: z.string().min(1, t`Оберіть день.`),
        name: z
            .string()
            .trim()
            .min(1, t`Вкажіть, чому день неробочий.`)
            .max(maxName),
    });
    const { control, register, handleSubmit, formState, setError } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { day: day?.day ?? "", name: day?.name ?? "" },
    });

    /**
     * Saves the day.
     * @param form The form values.
     */
    async function save(form: z.infer<typeof schema>): Promise<void> {
        try {
            await (day ? nonWorkingDaysApi.update(day.id, form) : nonWorkingDaysApi.create(form));
        } catch (failure) {
            const message = describeError(failure, t`Не вдалося зберегти неробочий день. Спробуйте ще раз.`);
            if (failure instanceof ApiError && failure.code === "non_working_day_taken") {
                setError("day", { message });
                return;
            }

            toast(message, { tone: "error" });
            return;
        }

        toast(t`Неробочий день збережено`);
        await refreshAppeals(queryClient);
        onClose();
    }

    return (
        <Dialog
            open={open}
            onClose={onClose}
            locked={formState.isSubmitting}
            title={day ? t`Редагування неробочого дня` : t`Новий неробочий день`}
            description={t`Суботи й неділі вже вважаються неробочими. Зміна вплине лише на строки, які обчислять після неї.`}
        >
            <form className={layout.stack} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
                <Field label={t`День`} required error={formState.errors.day?.message}>
                    {(ids) => (
                        <Controller
                            control={control}
                            name="day"
                            render={({ field }) => <DatePicker {...ids} value={field.value} onChange={field.onChange} />}
                        />
                    )}
                </Field>
                <Field label={t`Назва`} required hint={t`Наприклад, назва свята.`} error={formState.errors.name?.message}>
                    {(ids) => <TextInput {...ids} {...register("name")} maxLength={maxName} autoComplete="off" />}
                </Field>
                <DialogActions>
                    <Button variant="secondary" disabled={formState.isSubmitting} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" icon={Save} busy={formState.isSubmitting}>
                        {t`Зберегти неробочий день`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
