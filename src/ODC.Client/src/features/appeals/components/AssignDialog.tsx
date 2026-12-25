import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { UserCheck } from "lucide-react";
import { useState } from "react";
import { Controller, useForm } from "react-hook-form";
import { z } from "zod";
import type { AppealDto, UserLookupItemDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Checkbox } from "@/shared/ui/Checkbox";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Select } from "@/shared/ui/Select";
import { Textarea } from "@/shared/ui/Textarea";
import { appealOptionsQuery, appealsApi } from "@/features/appeals/api/appealsApi";
import { useAppealChange } from "@/features/appeals/hooks/useAppealChange";
import { maxNoteLength } from "@/features/appeals/lib/appeals";
import { ExecutorField } from "./ExecutorField";

/**
 * Props of the dialogs that change an appeal.
 */
export interface AppealChangeProps {
    /** The appeal. */
    readonly appeal: AppealDto;
    /** Whether the dialog is shown. */
    readonly open: boolean;
    /** Closes it. */
    readonly onClose: () => void;
}

/**
 * Gives an appeal to a unit and a person, and takes it under control.
 * @param props The props.
 * @returns The dialog.
 */
export function AssignDialog({ appeal, open, onClose }: AppealChangeProps) {
    const { t } = useLingui();
    const run = useAppealChange();
    const options = useQuery(appealOptionsQuery);
    const [executor, setExecutor] = useState<UserLookupItemDto | null>(
        appeal.executor && { ...appeal.executor, email: "", position: null },
    );
    const schema = z.object({
        unitId: z.string().min(1, t`Виберіть підрозділ.`),
        isControlled: z.boolean(),
        note: z.string().trim().max(maxNoteLength),
    });
    const { control, register, handleSubmit, formState } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { unitId: appeal.responsibleUnit.id, isControlled: appeal.isControlled, note: "" },
    });
    const units = (options.data?.responsibleUnits ?? []).map((unit) => ({ value: unit.id, label: unit.name, depth: unit.depth }));

    /**
     * Saves the assignment.
     * @param form The form values.
     */
    async function save(form: z.infer<typeof schema>): Promise<void> {
        const outcome = await run(
            () =>
                appealsApi.assign(appeal.id, {
                    unitId: form.unitId,
                    executorId: executor?.id ?? null,
                    isControlled: form.isControlled,
                    note: form.note || null,
                    revision: appeal.revision,
                }),
            t`Призначення збережено`,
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
            title={t`Призначити виконавця`}
            description={t`Виконавець отримає сповіщення зі строком розгляду.`}
        >
            <form className={layout.stack} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
                <Field label={t`Відповідальний підрозділ`} required error={formState.errors.unitId?.message}>
                    {(ids) => (
                        <Controller
                            control={control}
                            name="unitId"
                            render={({ field }) => (
                                <Select
                                    {...ids}
                                    ref={field.ref}
                                    value={field.value}
                                    onChange={field.onChange}
                                    onBlur={field.onBlur}
                                    placeholder={t`Виберіть підрозділ`}
                                    options={units}
                                />
                            )}
                        />
                    )}
                </Field>
                <ExecutorField person={executor} onPerson={setExecutor} />
                <Checkbox {...register("isControlled")} hint={t`Звернення буде у списку «На контролі».`}>
                    {t`Взяти на контроль`}
                </Checkbox>
                <Field label={t`Примітка`} error={formState.errors.note?.message}>
                    {(ids) => <Textarea {...ids} {...register("note")} maxLength={maxNoteLength} />}
                </Field>
                <DialogActions>
                    <Button variant="secondary" disabled={formState.isSubmitting} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" icon={UserCheck} busy={formState.isSubmitting}>
                        {t`Зберегти призначення`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
