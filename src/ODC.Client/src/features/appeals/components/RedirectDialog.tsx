import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { Forward } from "lucide-react";
import { Controller, useForm } from "react-hook-form";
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
import { maxNoteLength } from "@/features/appeals/lib/appeals";
import type { AppealChangeProps } from "./AssignDialog";

/** The longest name of the body an appeal is sent to (matches Appeal.BodyMaxLength). */
const maxAddressee = 300;

/**
 * Records that an appeal was sent to the body it concerns, which ends the work on it.
 * @param props The props.
 * @returns The dialog.
 */
export function RedirectDialog({ appeal, open, onClose }: AppealChangeProps) {
    const { t } = useLingui();
    const run = useAppealChange();
    const today = kyivDay(new Date());
    const redirectBy = appeal.rights.redirectBy ?? today;
    const last = redirectBy < today ? redirectBy : today;
    const until = formatDay(redirectBy);
    const schema = z.object({
        addressee: z
            .string()
            .trim()
            .min(1, t`Вкажіть, кому переслано звернення.`)
            .max(maxAddressee),
        day: z
            .string()
            .min(1, t`Вкажіть день пересилання.`)
            .refine(
                (day) => day === "" || (day >= appeal.receivedOn && day <= last),
                t`Оберіть день від надходження звернення, але не пізніше ${until} і не пізніше сьогодні.`,
            ),
        note: z.string().trim().max(maxNoteLength),
    });
    const { control, register, handleSubmit, formState } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { addressee: "", day: last, note: "" },
    });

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
                    note: form.note || null,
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
            description={t`Кабінет лише запише пересилання: сам лист надішліть окремо та повідомте заявника. Останній день для пересилання — ${until}.`}
        >
            <form className={layout.stack} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
                <Field label={t`Кому переслано`} required error={formState.errors.addressee?.message}>
                    {(ids) => <TextInput {...ids} {...register("addressee")} maxLength={maxAddressee} autoComplete="off" />}
                </Field>
                <Field label={t`День пересилання`} required error={formState.errors.day?.message}>
                    {(ids) => (
                        <Controller
                            control={control}
                            name="day"
                            render={({ field }) => (
                                <DatePicker {...ids} value={field.value} min={appeal.receivedOn} max={last} onChange={field.onChange} />
                            )}
                        />
                    )}
                </Field>
                <Field label={t`Примітка`} error={formState.errors.note?.message}>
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
