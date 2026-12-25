import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { RotateCcw } from "lucide-react";
import { useForm } from "react-hook-form";
import { z } from "zod";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Textarea } from "@/shared/ui/Textarea";
import { appealsApi } from "@/features/appeals/api/appealsApi";
import { useAppealChange } from "@/features/appeals/hooks/useAppealChange";
import { maxNoteLength } from "@/features/appeals/lib/appeals";
import type { AppealChangeProps } from "./AssignDialog";

/**
 * Takes a finished appeal back into work, with the reason.
 * @param props The props.
 * @returns The dialog.
 */
export function ReopenDialog({ appeal, open, onClose }: AppealChangeProps) {
    const { t } = useLingui();
    const run = useAppealChange();
    const schema = z.object({
        reason: z
            .string()
            .trim()
            .min(1, t`Вкажіть причину.`)
            .max(maxNoteLength, t`Причина не може бути довшою за ${maxNoteLength} символів.`),
    });
    const { register, handleSubmit, formState } = useForm({ resolver: zodResolver(schema), defaultValues: { reason: "" } });

    /**
     * Takes the appeal back.
     * @param form The form values.
     */
    async function save(form: z.infer<typeof schema>): Promise<void> {
        const outcome = await run(() => appealsApi.reopen(appeal.id, form.reason, appeal.revision), t`Звернення повернуто до роботи`);
        if (outcome !== "failed") {
            onClose();
        }
    }

    return (
        <Dialog
            open={open}
            onClose={onClose}
            locked={formState.isSubmitting}
            title={t`Повернути звернення до роботи?`}
            description={t`Підсумок і відповідь буде прибрано зі звернення, а строк залишиться таким, як був.`}
        >
            <form className={layout.stack} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
                <Field label={t`Причина`} required error={formState.errors.reason?.message}>
                    {(ids) => <Textarea {...ids} {...register("reason")} maxLength={maxNoteLength} />}
                </Field>
                <DialogActions>
                    <Button variant="secondary" disabled={formState.isSubmitting} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" icon={RotateCcw} busy={formState.isSubmitting}>
                        {t`Повернути до роботи`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
