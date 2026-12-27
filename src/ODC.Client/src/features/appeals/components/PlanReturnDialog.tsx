import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { Flag } from "lucide-react";
import { Controller, useForm, useWatch } from "react-hook-form";
import { z } from "zod";
import type { AppealReturnReason } from "@/shared/api/schema";
import { appealReturnReasonNames } from "@/shared/i18n/display";
import { formatDay } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Select } from "@/shared/ui/Select";
import { appealsApi } from "@/features/appeals/api/appealsApi";
import { useAppealChange } from "@/features/appeals/hooks/useAppealChange";
import { returnReasons, returnTermOf } from "@/features/appeals/lib/appeals";
import type { AppealChangeProps } from "./AssignDialog";

/**
 * Marks an appeal as one to return to the applicant: nothing is returned yet, the cabinet reminds of the term.
 * @param props The props.
 * @returns The dialog.
 */
export function PlanReturnDialog({ appeal, open, onClose }: AppealChangeProps) {
    const { t } = useLingui();
    const run = useAppealChange();
    const schema = z.object({
        reason: z.string().min(1, t`Оберіть, чому повертаєте.`),
    });
    const { control, handleSubmit, formState } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { reason: "" },
    });
    const reason = useWatch({ control, name: "reason" });
    const term = returnTermOf(appeal.rights, reason as AppealReturnReason | "");
    const last = formatDay(term);

    /**
     * Saves the mark.
     * @param form The form values.
     */
    async function save(form: z.infer<typeof schema>): Promise<void> {
        const outcome = await run(
            () => appealsApi.planReturn(appeal.id, { reason: form.reason as AppealReturnReason, revision: appeal.revision }),
            t`Позначку поставлено`,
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
            title={t`Позначити, що звернення треба повернути?`}
            description={t`Кабінет нагадає про строк повернення. Коли надішлете лист заявнику, запишіть повернення.`}
        >
            <form className={layout.stack} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
                <Field
                    label={t`Чому повертаєте`}
                    required
                    hint={term ? t`Повернути до ${last}` : undefined}
                    error={formState.errors.reason?.message}
                >
                    {(ids) => (
                        <Controller
                            control={control}
                            name="reason"
                            render={({ field }) => (
                                <Select
                                    {...ids}
                                    ref={field.ref}
                                    value={field.value}
                                    onChange={field.onChange}
                                    onBlur={field.onBlur}
                                    placeholder={t`Оберіть причину`}
                                    options={returnReasons.map((item) => ({ value: item, label: t(appealReturnReasonNames[item]) }))}
                                />
                            )}
                        />
                    )}
                </Field>
                <DialogActions>
                    <Button variant="secondary" disabled={formState.isSubmitting} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" icon={Flag} busy={formState.isSubmitting}>
                        {t`Поставити позначку`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
