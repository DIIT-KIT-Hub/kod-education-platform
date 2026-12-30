import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { Forward } from "lucide-react";
import { Controller, useForm, useWatch } from "react-hook-form";
import { z } from "zod";
import { formatDay, kyivDay } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { DatePicker } from "@/shared/ui/DatePicker";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Textarea } from "@/shared/ui/Textarea";
import { TextInput } from "@/shared/ui/TextInput";
import { appealsApi } from "@/features/appeals/api/appealsApi";
import { useAppealChange } from "@/features/appeals/hooks/useAppealChange";
import { isAfterTerm, maxNoteLength, timeOf } from "@/features/appeals/lib/appeals";
import type { AppealChangeProps } from "./AssignDialog";

/** The longest name of the body an appeal is sent to (matches Appeal.BodyMaxLength). */
const maxAddressee = 300;

/**
 * Records that an appeal was sent to the body it concerns, which ends the work on it. A day after the term is a warning, not
 * a refusal: the register shows what happened. An urgent request needs the time too, since its term is counted in hours.
 * @param props The props.
 * @returns The dialog.
 */
export function RedirectDialog({ appeal, open, onClose }: AppealChangeProps) {
    const { t } = useLingui();
    const run = useAppealChange();
    const today = kyivDay(new Date());
    const redirectBy = appeal.rights.redirectBy;
    const until = formatDay(redirectBy);
    const isRequest = appeal.kind === "InformationRequest";
    const outOfRange = t`Оберіть день між надходженням звернення та сьогодні.`;

    /**
     * Whether a day may stand in the form.
     * @param day The day, or an empty text, which has a message of its own.
     * @returns Whether it may.
     */
    function isPossible(day: string): boolean {
        return day === "" || (day >= appeal.receivedOn && day <= today);
    }

    const schema = z.object({
        addressee: z
            .string()
            .trim()
            .min(1, t`Вкажіть, кому переслано звернення.`)
            .max(maxAddressee),
        day: z
            .string()
            .min(1, t`Вкажіть день пересилання.`)
            .refine(isPossible, outOfRange),
        time: z.string().refine((time) => !appeal.isUrgent || time !== "", t`Вкажіть час пересилання.`),
        informedOn: z
            .string()
            .min(1, t`Вкажіть, коли повідомили заявника.`)
            .refine(isPossible, outOfRange),
        note: z
            .string()
            .trim()
            .min(1, t`Поясніть, чому це питання не Ваше.`)
            .max(maxNoteLength),
    });
    const { control, register, handleSubmit, formState } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { addressee: "", day: today, time: "", informedOn: today, note: "" },
    });
    const day = useWatch({ control, name: "day" });
    const warning = isAfterTerm(day, redirectBy)
        ? t`Переслати звернення можна було до ${until}. Кабінет запише, що його переслано із запізненням.`
        : undefined;

    /**
     * Saves the redirection.
     * @param form The form values.
     */
    async function save(form: z.infer<typeof schema>): Promise<void> {
        const outcome = await run(
            () =>
                appealsApi.redirect(appeal.id, {
                    addressee: form.addressee,
                    day: form.day,
                    time: appeal.isUrgent ? timeOf(form.time) : null,
                    informedOn: form.informedOn,
                    note: form.note,
                    revision: appeal.revision,
                }),
            t`Звернення переслано`,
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
            title={t`Записати пересилання за належністю?`}
            description={t`Кабінет лише запише пересилання: сам лист надішліть окремо та повідомте заявника. Строк пересилання — до ${until}.`}
        >
            <form className={layout.stack} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
                <Field
                    label={t`Кому переслано`}
                    required
                    hint={
                        appeal.kind === "Complaint"
                            ? t`Скаргу не можна пересилати тому органу чи тій особі, на яких скаржиться заявник.`
                            : undefined
                    }
                    error={formState.errors.addressee?.message}
                >
                    {(ids) => <TextInput {...ids} {...register("addressee")} maxLength={maxAddressee} autoComplete="off" />}
                </Field>
                <Field label={t`День пересилання`} required error={formState.errors.day?.message} warning={warning}>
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
                {appeal.isUrgent && (
                    <Field
                        label={t`Час пересилання`}
                        required
                        hint={t`Строк термінового запиту рахується в годинах.`}
                        error={formState.errors.time?.message}
                    >
                        {(ids) => <TextInput {...ids} {...register("time")} type="time" />}
                    </Field>
                )}
                <Field
                    label={t`Коли повідомили заявника`}
                    required
                    hint={isRequest ? t`Повідомте заявника в той самий день, коли пересилаєте запит.` : undefined}
                    error={formState.errors.informedOn?.message}
                >
                    {(ids) => (
                        <Controller
                            control={control}
                            name="informedOn"
                            render={({ field }) => (
                                <DatePicker {...ids} value={field.value} min={appeal.receivedOn} max={today} onChange={field.onChange} />
                            )}
                        />
                    )}
                </Field>
                <Field label={t`Чому це питання не Ваше`} required error={formState.errors.note?.message}>
                    {(ids) => <Textarea {...ids} {...register("note")} maxLength={maxNoteLength} />}
                </Field>
                <DialogActions>
                    <Button variant="secondary" disabled={formState.isSubmitting} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" icon={Forward} busy={formState.isSubmitting}>
                        {t`Записати пересилання`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
