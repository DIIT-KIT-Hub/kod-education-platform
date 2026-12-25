import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { FolderLock } from "lucide-react";
import { useForm } from "react-hook-form";
import { z } from "zod";
import { describeError } from "@/shared/api/problem";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Textarea } from "@/shared/ui/Textarea";
import { toast } from "@/shared/ui/Toast";
import { caseFilingApi, refreshFiling } from "@/features/documents/api/caseFilingApi";

/** The longest reason (matches LegalHold.ReasonMaxLength). */
const maxLength = 1000;

/**
 * Props of {@link HoldDocumentDialog}.
 */
export interface HoldDocumentDialogProps {
    /** The document. */
    readonly documentId: string;
    /** Whether the dialog is shown. */
    readonly open: boolean;
    /** Closes the dialog. */
    readonly onClose: () => void;
}

/**
 * Forbids the destruction of a document, with the reason.
 * @param props The props.
 * @returns The dialog.
 */
export function HoldDocumentDialog({ documentId, open, onClose }: HoldDocumentDialogProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const schema = z.object({
        reason: z
            .string()
            .trim()
            .min(1, t`Вкажіть причину.`)
            .max(maxLength, t`Причина не може бути довшою за ${maxLength} символів.`),
    });
    const { register, handleSubmit, formState, reset } = useForm({ resolver: zodResolver(schema), defaultValues: { reason: "" } });

    /**
     * Places the hold.
     * @param values The form values.
     */
    async function place(values: z.infer<typeof schema>): Promise<void> {
        try {
            await caseFilingApi.hold(documentId, values.reason);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося заборонити знищення. Спробуйте ще раз.`), { tone: "error" });
            return;
        }

        reset();
        onClose();
        toast(t`Знищення документа заборонено`);
        await refreshFiling(queryClient);
    }

    return (
        <Dialog
            open={open}
            onClose={onClose}
            locked={formState.isSubmitting}
            title={t`Заборонити знищення документа?`}
            description={t`Поки заборона діє, справу з цим документом не можна внести до акта про знищення.`}
        >
            <form className={layout.stack} noValidate onSubmit={(event) => void handleSubmit(place)(event)}>
                <Field label={t`Причина`} required error={formState.errors.reason?.message}>
                    {(ids) => <Textarea {...ids} {...register("reason")} maxLength={maxLength} />}
                </Field>
                <DialogActions>
                    <Button variant="secondary" disabled={formState.isSubmitting} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" icon={FolderLock} busy={formState.isSubmitting}>
                        {t`Заборонити знищення`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
