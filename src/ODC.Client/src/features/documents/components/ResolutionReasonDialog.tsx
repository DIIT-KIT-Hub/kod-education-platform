import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { CircleX, Undo2 } from "lucide-react";
import { useForm } from "react-hook-form";
import { z } from "zod";
import type { UserRefDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Textarea } from "@/shared/ui/Textarea";
import { maxReasonLength, resolutionsApi } from "@/features/documents/api/resolutionsApi";
import { useResolutionChange } from "@/features/documents/hooks/useResolutionChange";
import type { ResolutionChangeProps } from "./ResolutionAssigneesDialog";

/**
 * Props of {@link ResolutionReasonDialog}.
 */
export interface ResolutionReasonDialogProps extends ResolutionChangeProps {
    /** Whose report is returned; null when the resolution is cancelled. */
    readonly returned: UserRefDto | null;
}

/**
 * Asks why a report is returned (the reason is needed) or a resolution cancelled (it may be left out), and does it.
 * @param props The props.
 * @returns The dialog.
 */
export function ResolutionReasonDialog({ resolution, returned, open, onClose }: ResolutionReasonDialogProps) {
    const { t } = useLingui();
    const run = useResolutionChange();
    const text = z
        .string()
        .trim()
        .max(maxReasonLength, t`Причина не може бути довшою за ${maxReasonLength} символів.`);
    const schema = z.object({ reason: returned ? text.min(1, t`Вкажіть, що потрібно доробити.`) : text });
    const { register, handleSubmit, formState } = useForm({ resolver: zodResolver(schema), defaultValues: { reason: "" } });
    const name = returned?.fullName ?? "";

    /**
     * Returns the report or cancels the resolution.
     * @param form The form values.
     */
    async function decide(form: z.infer<typeof schema>): Promise<void> {
        const { id, revision } = resolution;
        const outcome = await (returned
            ? run(() => resolutionsApi.returnReport(id, returned.id, form.reason, revision), t`Звіт повернуто`)
            : run(() => resolutionsApi.cancel(id, form.reason || null, revision), t`Доручення скасовано`));
        if (outcome !== "failed") {
            onClose();
        }
    }

    return (
        <Dialog
            open={open}
            onClose={onClose}
            locked={formState.isSubmitting}
            title={returned ? t`Повернути звіт?` : t`Скасувати доручення?`}
            description={
                returned
                    ? t`${name} отримає сповіщення, побачить причину та зможе відзвітувати знову.`
                    : t`Виконувати його більше не потрібно. Відновити доручення не можна. Якщо частину передано далі, спершу завершіть або скасуйте її.`
            }
        >
            <form className={layout.stack} noValidate onSubmit={(event) => void handleSubmit(decide)(event)}>
                <Field
                    label={returned ? t`Що потрібно доробити` : t`Причина (необов'язково)`}
                    required={returned !== null}
                    error={formState.errors.reason?.message}
                >
                    {(ids) => <Textarea {...ids} {...register("reason")} maxLength={maxReasonLength} />}
                </Field>
                <DialogActions>
                    <Button variant="secondary" disabled={formState.isSubmitting} onClick={onClose}>
                        {returned ? t`Скасувати` : t`Не скасовувати`}
                    </Button>
                    <Button
                        type="submit"
                        variant={returned ? "primary" : "danger"}
                        icon={returned ? Undo2 : CircleX}
                        busy={formState.isSubmitting}
                    >
                        {returned ? t`Повернути звіт` : t`Скасувати доручення`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
