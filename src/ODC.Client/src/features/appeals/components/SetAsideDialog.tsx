import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { CircleSlash } from "lucide-react";
import { useState } from "react";
import { Controller, useForm, useWatch } from "react-hook-form";
import { z } from "zod";
import type { AppealSetAsideReason } from "@/shared/api/schema";
import { appealSetAsideReasonNames } from "@/shared/i18n/display";
import { kyivDay } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { DatePicker } from "@/shared/ui/DatePicker";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Select } from "@/shared/ui/Select";
import { Textarea } from "@/shared/ui/Textarea";
import { TextInput } from "@/shared/ui/TextInput";
import { appealsApi } from "@/features/appeals/api/appealsApi";
import { useAppealChange } from "@/features/appeals/hooks/useAppealChange";
import { maxDecidedByLength, maxNoteLength, setAsideReasonsOf } from "@/features/appeals/lib/appeals";
import styles from "./appeals.module.css";
import type { AppealChangeProps } from "./AssignDialog";
import { PreviousAppealField, type PreviousAppeal } from "./PreviousAppealField";

/**
 * Records the decision not to consider an appeal: a repeated one whose first was answered, or a complaint that came too late.
 * @param props The props.
 * @returns The dialog.
 */
export function SetAsideDialog({ appeal, open, onClose }: AppealChangeProps) {
    const { t } = useLingui();
    const run = useAppealChange();
    const today = kyivDay(new Date());
    const reasons = setAsideReasonsOf(appeal.kind);
    const [previous, setPrevious] = useState<PreviousAppeal | null>(appeal.previousAppeal);
    const outOfRange = t`Оберіть день між надходженням звернення та сьогодні.`;

    /**
     * Whether a day may stand in the form.
     * @param day The day, or an empty text, which has a message of its own.
     * @returns Whether it may.
     */
    function isPossible(day: string): boolean {
        return day === "" || (day >= appeal.receivedOn && day <= today);
    }

    const schema = z
        .object({
            reason: z.string().min(1, t`Оберіть причину.`),
            previousId: z.string(),
            decidedBy: z
                .string()
                .trim()
                .min(1, t`Вкажіть, хто вирішив.`)
                .max(maxDecidedByLength),
            decidedOn: z
                .string()
                .min(1, t`Вкажіть день рішення.`)
                .refine(isPossible, outOfRange),
            informedOn: z
                .string()
                .min(1, t`Вкажіть, коли повідомили заявника.`)
                .refine(isPossible, outOfRange),
            explanation: z
                .string()
                .trim()
                .min(1, t`Поясніть рішення.`)
                .max(maxNoteLength),
        })
        .superRefine((values, context) => {
            if (values.reason === "Repeated" && values.previousId === "") {
                context.addIssue({
                    code: "custom",
                    path: ["previousId"],
                    message: t`Оберіть попереднє звернення, на яке вже відповіли.`,
                });
            }

            if (values.informedOn !== "" && values.informedOn < values.decidedOn) {
                context.addIssue({
                    code: "custom",
                    path: ["informedOn"],
                    message: t`Заявника повідомляють у день рішення або пізніше.`,
                });
            }
        });
    const { control, register, handleSubmit, setValue, formState } = useForm({
        resolver: zodResolver(schema),
        defaultValues: {
            // A single reason needs no choice.
            reason: reasons.length === 1 ? "Repeated" : "",
            previousId: appeal.previousAppeal?.id ?? "",
            decidedBy: "",
            decidedOn: today,
            informedOn: today,
            explanation: "",
        },
    });
    const reason = useWatch({ control, name: "reason" });

    /**
     * Takes the previous appeal, or none.
     * @param next The appeal.
     */
    function choosePrevious(next: PreviousAppeal | null): void {
        setPrevious(next);
        setValue("previousId", next?.id ?? "", { shouldValidate: formState.isSubmitted });
    }

    /**
     * Saves the decision.
     * @param form The form values.
     */
    async function save(form: z.infer<typeof schema>): Promise<void> {
        const outcome = await run(
            () =>
                appealsApi.setAside(appeal.id, {
                    reason: form.reason as AppealSetAsideReason,
                    previousAppealId: form.reason === "Repeated" ? form.previousId : null,
                    decidedBy: form.decidedBy,
                    decidedOn: form.decidedOn,
                    informedOn: form.informedOn,
                    explanation: form.explanation,
                    revision: appeal.revision,
                }),
            t`Рішення записано`,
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
            title={t`Залишити звернення без розгляду?`}
            description={t`Таке рішення ухвалює керівник. Кабінет лише запише його: заявника повідомте окремо.`}
        >
            <form className={layout.stack} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
                <Field label={t`Причина`} required error={formState.errors.reason?.message}>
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
                                    options={reasons.map((item) => ({ value: item, label: t(appealSetAsideReasonNames[item]) }))}
                                />
                            )}
                        />
                    )}
                </Field>
                {reason === "Repeated" && (
                    <PreviousAppealField
                        appeal={previous}
                        onAppeal={choosePrevious}
                        hint={t`Закрите звернення цього заявника з того самого питання. Щонайменше два символи.`}
                        closedOnly
                        exceptId={appeal.id}
                        required
                        error={formState.errors.previousId?.message}
                    />
                )}
                {reason === "LateComplaint" && (
                    <Alert>
                        {t`Якщо заявник пропустив строк із поважної причини, закон дозволяє його поновити. Спершу з'ясуйте причину.`}
                    </Alert>
                )}
                <Field label={t`Хто вирішив`} required hint={t`Посада та ім'я керівника.`} error={formState.errors.decidedBy?.message}>
                    {(ids) => <TextInput {...ids} {...register("decidedBy")} maxLength={maxDecidedByLength} autoComplete="off" />}
                </Field>
                <div className={styles.dates}>
                    <Field label={t`День рішення`} required error={formState.errors.decidedOn?.message}>
                        {(ids) => (
                            <Controller
                                control={control}
                                name="decidedOn"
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
                <Field label={t`Пояснення`} required error={formState.errors.explanation?.message}>
                    {(ids) => <Textarea {...ids} {...register("explanation")} maxLength={maxNoteLength} />}
                </Field>
                <DialogActions>
                    <Button variant="secondary" disabled={formState.isSubmitting} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" icon={CircleSlash} busy={formState.isSubmitting}>
                        {t`Записати рішення`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
