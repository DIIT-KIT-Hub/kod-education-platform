import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { EyeOff } from "lucide-react";
import { useForm } from "react-hook-form";
import { z } from "zod";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Textarea } from "@/shared/ui/Textarea";
import { maxReasonLength, resolutionsApi } from "@/features/documents/api/resolutionsApi";
import { useResolutionChange } from "@/features/documents/hooks/useResolutionChange";
import type { ResolutionChangeProps } from "./ResolutionAssigneesDialog";

/**
 * Asks why a resolution is taken off control, and does it. The reason stays with the resolution and in the control report.
 * @param props The props.
 * @returns The dialog.
 */
export function ResolutionControlDialog({ resolution, open, onClose }: ResolutionChangeProps) {
    const { t } = useLingui();
    const run = useResolutionChange();
    const schema = z.object({
        reason: z
            .string()
            .trim()
            .min(1, t`Вкажіть, чому контроль більше не потрібен.`)
            .max(maxReasonLength, t`Причина не може бути довшою за ${maxReasonLength} символів.`),
    });
    const { register, handleSubmit, formState } = useForm({ resolver: zodResolver(schema), defaultValues: { reason: "" } });

    /**
     * Takes the resolution off control.
     * @param form The form values.
     */
    async function save(form: z.infer<typeof schema>): Promise<void> {
        const outcome = await run(
            () => resolutionsApi.takeOffControl(resolution.id, form.reason, resolution.revision),
            t`Доручення знято з контролю`,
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
            title={t`Зняти доручення з контролю?`}
            description={t`Виконувати його й далі потрібно. Причину буде видно в дорученні та на сторінці «Контроль виконання».`}
        >
            <form className={layout.stack} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
                <Field label={t`Причина`} required error={formState.errors.reason?.message}>
                    {(ids) => <Textarea {...ids} {...register("reason")} maxLength={maxReasonLength} data-initial-focus="" />}
                </Field>
                <DialogActions>
                    <Button variant="secondary" disabled={formState.isSubmitting} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" icon={EyeOff} busy={formState.isSubmitting}>
                        {t`Зняти з контролю`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
