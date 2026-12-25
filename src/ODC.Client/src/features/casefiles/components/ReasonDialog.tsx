import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import type { LucideIcon } from "lucide-react";
import { useForm } from "react-hook-form";
import { z } from "zod";
import { describeError } from "@/shared/api/problem";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Textarea } from "@/shared/ui/Textarea";
import { toast } from "@/shared/ui/Toast";
import { maxReasonLength } from "@/features/casefiles/lib/caseFiles";

/**
 * Props of {@link ReasonDialog}.
 */
export interface ReasonDialogProps {
    /** Whether the dialog is shown. */
    readonly open: boolean;
    /** The question. */
    readonly title: string;
    /** What follows. */
    readonly description: string;
    /** The button: the action itself. */
    readonly action: string;
    /** The icon of the button. */
    readonly icon: LucideIcon;
    /** Whether the action is a refusal. */
    readonly danger?: boolean;
    /** Closes the dialog without the action. */
    readonly onClose: () => void;
    /** Does the action; a failure keeps the dialog open with what was typed. */
    readonly onConfirm: (reason: string) => Promise<void>;
}

/**
 * Asks for the reason of an action on a case or an act.
 * @param props The props.
 * @returns The dialog.
 */
export function ReasonDialog({ open, title, description, action, icon, danger = false, onClose, onConfirm }: ReasonDialogProps) {
    const { t } = useLingui();
    const schema = z.object({
        reason: z
            .string()
            .trim()
            .min(1, t`Вкажіть причину.`)
            .max(maxReasonLength, t`Причина не може бути довшою за ${maxReasonLength} символів.`),
    });
    const { register, handleSubmit, formState, reset } = useForm({ resolver: zodResolver(schema), defaultValues: { reason: "" } });

    /**
     * Does the action.
     * @param values The form values.
     */
    async function submit(values: z.infer<typeof schema>): Promise<void> {
        try {
            await onConfirm(values.reason);
            reset();
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося виконати дію. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    return (
        <Dialog open={open} onClose={onClose} locked={formState.isSubmitting} title={title} description={description}>
            <form className={layout.stack} noValidate onSubmit={(event) => void handleSubmit(submit)(event)}>
                <Field label={t`Причина`} required error={formState.errors.reason?.message}>
                    {(ids) => <Textarea {...ids} {...register("reason")} maxLength={maxReasonLength} />}
                </Field>
                <DialogActions>
                    <Button variant="secondary" disabled={formState.isSubmitting} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" variant={danger ? "danger" : "primary"} icon={icon} busy={formState.isSubmitting}>
                        {action}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
