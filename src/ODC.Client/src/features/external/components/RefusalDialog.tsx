import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { CircleX } from "lucide-react";
import { useForm } from "react-hook-form";
import { z } from "zod";
import { describeError } from "@/shared/api/problem";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Textarea } from "@/shared/ui/Textarea";
import { toast } from "@/shared/ui/Toast";
import { externalSigningApi } from "@/features/external/api/externalSigningApi";
import { endsVisit } from "@/features/external/lib/visit";

/** The longest reason (matches DocumentSigner.CommentMaxLength). */
const maxLength = 1000;

/**
 * Props of {@link RefusalDialog}.
 */
export interface RefusalDialogProps {
    /** Whether the dialog is shown. */
    readonly open: boolean;
    /** Closes it without a refusal. */
    readonly onClose: () => void;
    /** Called once the refusal is stored. */
    readonly onRefused: () => void;
    /** Called when the server says that the visit is over. */
    readonly onClosed: () => void;
}

/**
 * Asks why the person does not sign.
 * @param props The props.
 * @returns The dialog.
 */
export function RefusalDialog({ open, onClose, onRefused, onClosed }: RefusalDialogProps) {
    const { t } = useLingui();
    const schema = z.object({
        reason: z
            .string()
            .trim()
            .min(1, t`Вкажіть причину відмови.`)
            .max(maxLength, t`Причина не може бути довшою за ${maxLength} символів.`),
    });
    const { register, handleSubmit, formState } = useForm({ resolver: zodResolver(schema), defaultValues: { reason: "" } });

    /**
     * Sends the refusal.
     * @param form The form values.
     */
    async function refuse({ reason }: z.infer<typeof schema>): Promise<void> {
        try {
            await externalSigningApi.refuse(reason);
            onRefused();
        } catch (failure) {
            if (endsVisit(failure)) {
                onClosed();
            } else {
                toast(describeError(failure, t`Не вдалося надіслати відмову. Спробуйте ще раз.`), { tone: "error" });
            }
        }
    }

    return (
        <Dialog
            open={open}
            onClose={onClose}
            locked={formState.isSubmitting}
            title={t`Відмовитися від підпису?`}
            description={t`Автор побачить причину, а документ повернеться до нього. Підписати його за цим запрошенням Ви вже не зможете.`}
        >
            <form className={layout.stack} noValidate onSubmit={handleSubmit(refuse)}>
                <Field label={t`Причина`} required error={formState.errors.reason?.message}>
                    {(control) => <Textarea {...control} {...register("reason")} maxLength={maxLength} />}
                </Field>
                <DialogActions>
                    <Button variant="secondary" disabled={formState.isSubmitting} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" variant="danger" icon={CircleX} busy={formState.isSubmitting}>
                        {t`Відмовитися`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
