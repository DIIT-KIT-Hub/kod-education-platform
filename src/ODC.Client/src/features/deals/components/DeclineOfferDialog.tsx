import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { Ban } from "lucide-react";
import { useForm } from "react-hook-form";
import { z } from "zod";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Textarea } from "@/shared/ui/Textarea";
import { dealsApi } from "@/features/deals/api/dealsApi";
import { useDealChange } from "@/features/deals/hooks/useDealChange";
import { maxDeclineReason } from "@/features/deals/lib/deals";
import type { OfferDecisionProps } from "./AcceptOfferDialog";

/**
 * Declines an offered file with a reason, which the one who offered it reads.
 * @param props The props.
 * @returns The dialog.
 */
export function DeclineOfferDialog({ roomId, offer, onClose }: OfferDecisionProps) {
    const { t } = useLingui();
    const run = useDealChange();
    const schema = z.object({
        reason: z
            .string()
            .trim()
            .min(1, t`Напишіть, чому відхиляєте файл.`)
            .max(maxDeclineReason),
    });
    const { register, handleSubmit, formState } = useForm({ resolver: zodResolver(schema), defaultValues: { reason: "" } });

    /**
     * Declines the file.
     * @param form The form values.
     */
    async function save(form: z.infer<typeof schema>): Promise<void> {
        const saved = await run(() => dealsApi.decline(roomId, offer.id, form.reason), t`Файл відхилено`);
        if (saved) {
            onClose();
        }
    }

    return (
        <Dialog
            open
            onClose={onClose}
            locked={formState.isSubmitting}
            title={t`Відхилити файл?`}
            description={t`Файл «${offer.fileName}» буде видалено. Причину побачать той, хто його запропонував, і ведучі угоди.`}
        >
            <form className={layout.stack} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
                <Field label={t`Причина`} required error={formState.errors.reason?.message}>
                    {(ids) => <Textarea {...ids} {...register("reason")} maxLength={maxDeclineReason} data-initial-focus />}
                </Field>
                <DialogActions>
                    <Button variant="secondary" disabled={formState.isSubmitting} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" variant="danger" icon={Ban} busy={formState.isSubmitting}>
                        {t`Відхилити файл`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
