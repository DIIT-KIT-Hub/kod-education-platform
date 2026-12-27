import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { CalendarMinus2 } from "lucide-react";
import { Controller, useForm } from "react-hook-form";
import { z } from "zod";
import { formatDay, kyivDay } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { DatePicker } from "@/shared/ui/DatePicker";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Textarea } from "@/shared/ui/Textarea";
import { appealsApi } from "@/features/appeals/api/appealsApi";
import { useAppealChange } from "@/features/appeals/hooks/useAppealChange";
import { maxNoteLength } from "@/features/appeals/lib/appeals";
import type { AppealChangeProps } from "./AssignDialog";

/**
 * Brings the deadline of an appeal closer, with the reason.
 * @param props The props.
 * @returns The dialog.
 */
export function ShortenDialog({ appeal, open, onClose }: AppealChangeProps) {
    const { t } = useLingui();
    const run = useAppealChange();
    const first = kyivDay(new Date());
    const last = appeal.rights.shortenUntil ?? first;
    const from = formatDay(first);
    const to = formatDay(last);
    const current = formatDay(appeal.dueOn);
    const schema = z.object({
        dueOn: z
            .string()
            .min(1, t`Оберіть новий строк.`)
            .refine((day) => day === "" || (day >= first && day <= last), t`Оберіть день від ${from} до ${to}.`),
        reason: z
            .string()
            .trim()
            .min(1, t`Вкажіть причину.`)
            .max(maxNoteLength),
    });
    const { control, register, handleSubmit, formState } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { dueOn: "", reason: "" },
    });

    /**
     * Saves the new deadline.
     * @param form The form values.
     */
    async function save(form: z.infer<typeof schema>): Promise<void> {
        const outcome = await run(() => appealsApi.shorten(appeal.id, { ...form, revision: appeal.revision }), t`Строк скорочено`);
        if (outcome !== "failed") {
            onClose();
        }
    }

    return (
        <Dialog
            open={open}
            onClose={onClose}
            locked={formState.isSubmitting}
            title={t`Скоротити строк розгляду?`}
            description={t`Зараз строк — до ${current}. Нагадування приходитимуть за новим строком.`}
        >
            <form className={layout.stack} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
                <Field label={t`Новий строк`} required error={formState.errors.dueOn?.message}>
                    {(ids) => (
                        <Controller
                            control={control}
                            name="dueOn"
                            render={({ field }) => (
                                <DatePicker {...ids} value={field.value} min={first} max={last} onChange={field.onChange} />
                            )}
                        />
                    )}
                </Field>
                <Field label={t`Причина`} required error={formState.errors.reason?.message}>
                    {(ids) => <Textarea {...ids} {...register("reason")} maxLength={maxNoteLength} />}
                </Field>
                <DialogActions>
                    <Button variant="secondary" disabled={formState.isSubmitting} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" icon={CalendarMinus2} busy={formState.isSubmitting}>
                        {t`Скоротити строк`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
