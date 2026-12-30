import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { CircleCheck } from "lucide-react";
import { Controller, useForm } from "react-hook-form";
import { z } from "zod";
import type { AppealOutcome } from "@/shared/api/schema";
import { appealOutcomeNames } from "@/shared/i18n/display";
import { kyivDay } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { DatePicker } from "@/shared/ui/DatePicker";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Select } from "@/shared/ui/Select";
import { Textarea } from "@/shared/ui/Textarea";
import { TextInput } from "@/shared/ui/TextInput";
import { appealsApi } from "@/features/appeals/api/appealsApi";
import { useAppealChange } from "@/features/appeals/hooks/useAppealChange";
import { appealOutcomes, maxNoteLength, timeOf } from "@/features/appeals/lib/appeals";
import type { AppealChangeProps } from "./AssignDialog";

/**
 * Closes an appeal with its outcome. One without a signed answer document also needs the day of the answer and how it was
 * given, an urgent request the time too: its term is counted in hours.
 * @param props The props.
 * @returns The dialog.
 */
export function CloseDialog({ appeal, open, onClose }: AppealChangeProps) {
    const { t } = useLingui();
    const run = useAppealChange();
    const today = kyivDay(new Date());
    const isAnswered = appeal.state === "Answered";
    const needsTime = appeal.isUrgent && !isAnswered;
    const schema = z.object({
        outcome: z.string().min(1, t`Оберіть підсумок розгляду.`),
        answeredOn: z
            .string()
            .refine((day) => isAnswered || day !== "", t`Вкажіть день відповіді.`)
            .refine(
                (day) => isAnswered || day === "" || (day >= appeal.receivedOn && day <= today),
                t`Оберіть день між надходженням звернення та сьогодні.`,
            ),
        answeredTime: z.string().refine((time) => !needsTime || time !== "", t`Вкажіть час відповіді.`),
        note: z
            .string()
            .trim()
            .max(maxNoteLength)
            .refine((text) => isAnswered || text !== "", t`Опишіть, як заявнику надали відповідь.`),
    });
    const { control, register, handleSubmit, formState } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { outcome: "", answeredOn: isAnswered ? "" : today, answeredTime: "", note: "" },
    });

    /**
     * Closes the appeal.
     * @param form The form values.
     */
    async function save(form: z.infer<typeof schema>): Promise<void> {
        const outcome = await run(
            () =>
                appealsApi.close(appeal.id, {
                    outcome: form.outcome as AppealOutcome,
                    answeredOn: isAnswered ? null : form.answeredOn,
                    answeredTime: needsTime ? timeOf(form.answeredTime) : null,
                    note: form.note || null,
                    revision: appeal.revision,
                }),
            t({ message: "Звернення закрито", context: "appeal" }),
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
            title={t({ message: "Закрити звернення?", context: "appeal" })}
            description={
                isAnswered
                    ? t`Відповідь уже підписано. Залишилося вказати підсумок розгляду.`
                    : t`Звернення закриється без документа-відповіді, тому вкажіть, коли та як відповіли заявнику.`
            }
        >
            <form className={layout.stack} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
                <Field label={t`Підсумок розгляду`} required error={formState.errors.outcome?.message}>
                    {(ids) => (
                        <Controller
                            control={control}
                            name="outcome"
                            render={({ field }) => (
                                <Select
                                    {...ids}
                                    ref={field.ref}
                                    value={field.value}
                                    onChange={field.onChange}
                                    onBlur={field.onBlur}
                                    placeholder={t`Оберіть підсумок`}
                                    options={appealOutcomes.map((item) => ({ value: item, label: t(appealOutcomeNames[item]) }))}
                                />
                            )}
                        />
                    )}
                </Field>
                {!isAnswered && (
                    <Field label={t`День відповіді`} required error={formState.errors.answeredOn?.message}>
                        {(ids) => (
                            <Controller
                                control={control}
                                name="answeredOn"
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
                )}
                {needsTime && (
                    <Field
                        label={t`Час відповіді`}
                        required
                        hint={t`Строк термінового запиту рахується в годинах.`}
                        error={formState.errors.answeredTime?.message}
                    >
                        {(ids) => <TextInput {...ids} {...register("answeredTime")} type="time" />}
                    </Field>
                )}
                <Field
                    label={isAnswered ? t`Примітка` : t`Як надали відповідь`}
                    required={!isAnswered}
                    error={formState.errors.note?.message}
                >
                    {(ids) => <Textarea {...ids} {...register("note")} maxLength={maxNoteLength} />}
                </Field>
                <DialogActions>
                    <Button variant="secondary" disabled={formState.isSubmitting} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" icon={CircleCheck} busy={formState.isSubmitting}>
                        {t({ message: "Закрити звернення", context: "appeal" })}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
