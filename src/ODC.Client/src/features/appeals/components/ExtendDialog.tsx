import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { CalendarClock } from "lucide-react";
import { Controller, useForm } from "react-hook-form";
import { z } from "zod";
import { formatDay, kyivDay } from "@/shared/i18n/format";
import { dayAfter } from "@/shared/lib/deadlines";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { DatePicker } from "@/shared/ui/DatePicker";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Textarea } from "@/shared/ui/Textarea";
import { appealsApi } from "@/features/appeals/api/appealsApi";
import { useAppealChange } from "@/features/appeals/hooks/useAppealChange";
import { maxNoteLength } from "@/features/appeals/lib/appeals";
import styles from "./appeals.module.css";
import type { AppealChangeProps } from "./AssignDialog";

/**
 * Extends the deadline of an appeal up to the longest one allowed, with the reason and the day the applicant was told.
 * @param props The props.
 * @returns The dialog.
 */
export function ExtendDialog({ appeal, open, onClose }: AppealChangeProps) {
    const { t } = useLingui();
    const run = useAppealChange();
    const today = kyivDay(new Date());
    const first = dayAfter(appeal.dueOn, 1);
    const last = appeal.rights.extendUntil ?? first;
    const from = formatDay(first);
    const to = formatDay(last);
    const schema = z.object({
        dueOn: z
            .string()
            .min(1, t`Оберіть новий строк.`)
            .refine((day) => day === "" || (day >= first && day <= last), t`Оберіть день від ${from} до ${to}.`),
        informedOn: z
            .string()
            .min(1, t`Вкажіть, коли повідомили заявника.`)
            .refine(
                (day) => day === "" || (day >= appeal.receivedOn && day <= today),
                t`Оберіть день між надходженням звернення та сьогодні.`,
            ),
        reason: z
            .string()
            .trim()
            .min(1, t`Вкажіть причину.`)
            .max(maxNoteLength, t`Причина не може бути довшою за ${maxNoteLength} символів.`),
    });
    const { control, register, handleSubmit, formState } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { dueOn: "", informedOn: today, reason: "" },
    });

    /**
     * Saves the new deadline.
     * @param form The form values.
     */
    async function save(form: z.infer<typeof schema>): Promise<void> {
        const outcome = await run(() => appealsApi.extend(appeal.id, { ...form, revision: appeal.revision }), t`Строк продовжено`);
        if (outcome !== "failed") {
            onClose();
        }
    }

    return (
        <Dialog
            open={open}
            onClose={onClose}
            locked={formState.isSubmitting}
            title={t`Продовжити строк розгляду?`}
            description={t`Спершу повідомте заявника про продовження та його причину. Найпізніший строк — ${to}.`}
        >
            <form className={layout.stack} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
                <div className={styles.dates}>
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
                    <Field label={t`Коли повідомили заявника`} required error={formState.errors.informedOn?.message}>
                        {(ids) => (
                            <Controller
                                control={control}
                                name="informedOn"
                                render={({ field }) => (
                                    <DatePicker
                                        {...ids}
                                        value={field.value}
                                        min={appeal.receivedOn}
                                        max={today}
                                        onChange={field.onChange}
                                    />
                                )}
                            />
                        )}
                    </Field>
                </div>
                <Field label={t`Причина`} required error={formState.errors.reason?.message}>
                    {(ids) => <Textarea {...ids} {...register("reason")} maxLength={maxNoteLength} />}
                </Field>
                <DialogActions>
                    <Button variant="secondary" disabled={formState.isSubmitting} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" icon={CalendarClock} busy={formState.isSubmitting}>
                        {t`Продовжити строк`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
