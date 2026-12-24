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

/** The longest comment or reason (matches DocumentSigner.CommentMaxLength). */
const maxLength = 1000;

/**
 * Props of {@link DecisionDialog}.
 */
export interface DecisionDialogProps {
    /** Whether the dialog is shown. */
    readonly open: boolean;
    /** The question. */
    readonly title: string;
    /** What follows the decision. */
    readonly description: string;
    /** The button that decides: the action itself. */
    readonly action: string;
    /** The icon of that button. */
    readonly icon: LucideIcon;
    /** Whether the document is refused: the text is then its reason, which must be given. */
    readonly refusal?: boolean;
    /** Called when the dialog closes without a decision. */
    readonly onClose: () => void;
    /** Sends the decision with its text; a failure keeps the dialog open. */
    readonly onDecide: (text: string) => Promise<void>;
}

/**
 * Asks for the words of a decision on a document: the reason of a refusal, or what an approver adds.
 * @param props The props.
 * @returns The dialog.
 */
export function DecisionDialog({ open, title, description, action, icon, refusal = false, onClose, onDecide }: DecisionDialogProps) {
    const { t } = useLingui();
    const text = z.string().trim();
    const schema = z.object({
        text: refusal
            ? text.min(1, t`Вкажіть причину відмови.`).max(maxLength, t`Причина не може бути довшою за ${maxLength} символів.`)
            : text.max(maxLength, t`Коментар не може бути довшим за ${maxLength} символів.`),
    });
    const { register, handleSubmit, formState, reset } = useForm({ resolver: zodResolver(schema), defaultValues: { text: "" } });

    /**
     * Sends the decision.
     * @param values The form values.
     */
    async function decide(values: z.infer<typeof schema>): Promise<void> {
        try {
            await onDecide(values.text);
            reset();
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося виконати дію. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    return (
        <Dialog open={open} onClose={onClose} locked={formState.isSubmitting} title={title} description={description}>
            <form className={layout.stack} noValidate onSubmit={handleSubmit(decide)}>
                <Field label={refusal ? t`Причина` : t`Коментар (необов'язково)`} required={refusal} error={formState.errors.text?.message}>
                    {(control) => <Textarea {...control} {...register("text")} maxLength={maxLength} />}
                </Field>
                <DialogActions>
                    <Button variant="secondary" disabled={formState.isSubmitting} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" variant={refusal ? "danger" : "primary"} icon={icon} busy={formState.isSubmitting}>
                        {action}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
