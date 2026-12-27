import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { Undo2 } from "lucide-react";
import { Controller, useForm, useWatch } from "react-hook-form";
import { z } from "zod";
import type { AppealReturnReason } from "@/shared/api/schema";
import { appealReturnReasonNames } from "@/shared/i18n/display";
import { formatDay, kyivDay } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { DatePicker } from "@/shared/ui/DatePicker";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Select } from "@/shared/ui/Select";
import { Textarea } from "@/shared/ui/Textarea";
import { appealsApi } from "@/features/appeals/api/appealsApi";
import { useAppealChange } from "@/features/appeals/hooks/useAppealChange";
import { isAfterTerm, maxNoteLength, returnReasons, returnTermOf } from "@/features/appeals/lib/appeals";
import type { AppealChangeProps } from "./AssignDialog";

/**
 * Records that an appeal was returned to the applicant with an explanation, which ends the work on it. A day after the term
 * is a warning, not a refusal: the register shows what happened.
 * @param props The props.
 * @returns The dialog.
 */
export function ReturnDialog({ appeal, open, onClose }: AppealChangeProps) {
    const { t } = useLingui();
    const run = useAppealChange();
    const today = kyivDay(new Date());
    const schema = z.object({
        reason: z.string().min(1, t`Оберіть, чому повертаєте.`),
        day: z
            .string()
            .min(1, t`Вкажіть день повернення.`)
            .refine(
                (day) => day === "" || (day >= appeal.receivedOn && day <= today),
                t`Оберіть день між надходженням звернення та сьогодні.`,
            ),
        explanation: z
            .string()
            .trim()
            .min(1, t`Напишіть, що заявнику треба виправити.`)
            .max(maxNoteLength),
    });
    const { control, register, handleSubmit, formState } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { reason: appeal.return?.reason ?? "", day: today, explanation: "" },
    });
    const [reason, day] = useWatch({ control, name: ["reason", "day"] });
    const term = returnTermOf(appeal.rights, reason as AppealReturnReason | "");
    const last = formatDay(term);
    const warning = isAfterTerm(day, term)
        ? t`Строк повернення минув ${last}. Можливо, звернення вже треба розглянути по суті.`
        : undefined;

    /**
     * Saves the return.
     * @param form The form values.
     */
    async function save(form: z.infer<typeof schema>): Promise<void> {
        const outcome = await run(
            () =>
                appealsApi.returnToApplicant(appeal.id, {
                    reason: form.reason as AppealReturnReason,
                    day: form.day,
                    explanation: form.explanation,
                    revision: appeal.revision,
                }),
            t`Повернення записано`,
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
            title={t`Повернути звернення заявнику?`}
            description={t`Кабінет лише запише повернення: сам лист із роз'ясненнями надішліть окремо.`}
        >
            <form className={layout.stack} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
                <Field label={t`Чому повертаєте`} required error={formState.errors.reason?.message}>
                    {(ids) => (
                        <Controller
                            control={control}
                            name="reason"
                            render={({ field }) => (
                                <Select
                                    {...ids}
                                    ref={field.ref}
                                    value={field.value}
                                    onChange={field.onChange}
                                    onBlur={field.onBlur}
                                    placeholder={t`Оберіть причину`}
                                    options={returnReasons.map((item) => ({ value: item, label: t(appealReturnReasonNames[item]) }))}
                                />
                            )}
                        />
                    )}
                </Field>
                <Field label={t`Коли повернули`} required error={formState.errors.day?.message} warning={warning}>
                    {(ids) => (
                        <Controller
                            control={control}
                            name="day"
                            render={({ field }) => (
                                <DatePicker {...ids} value={field.value} min={appeal.receivedOn} max={today} onChange={field.onChange} />
                            )}
                        />
                    )}
                </Field>
                <Field label={t`Роз'яснення заявнику`} required error={formState.errors.explanation?.message}>
                    {(ids) => <Textarea {...ids} {...register("explanation")} maxLength={maxNoteLength} />}
                </Field>
                <DialogActions>
                    <Button variant="secondary" disabled={formState.isSubmitting} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" icon={Undo2} busy={formState.isSubmitting}>
                        {t`Записати повернення`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
