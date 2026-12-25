import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { CalendarClock } from "lucide-react";
import { useState } from "react";
import { Controller, useForm } from "react-hook-form";
import { z } from "zod";
import { ApiError, describeError } from "@/shared/api/problem";
import type { DocumentDetailsDto, DocumentStageDto } from "@/shared/api/schema";
import { kyivDay } from "@/shared/i18n/format";
import { dayAfter } from "@/shared/lib/deadlines";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { DatePicker } from "@/shared/ui/DatePicker";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Textarea } from "@/shared/ui/Textarea";
import { toast } from "@/shared/ui/Toast";
import { deadlinesApi, type DeadlineForm } from "@/features/documents/api/deadlinesApi";
import { refreshDocuments } from "@/features/documents/api/documentsApi";
import { maxDaysLimit } from "@/features/documents/lib/route";

/** The longest reason (matches DocumentDeadlineChange.ReasonMaxLength). */
const maxReasonLength = 500;

/**
 * Props of {@link MoveDeadline}.
 */
export interface MoveDeadlineProps {
    /** The document. */
    readonly document: DocumentDetailsDto;
    /** The stage it waits on. */
    readonly stage: DocumentStageDto;
}

/**
 * The button that gives the current stage another deadline, with its dialog.
 * @param props The props.
 * @returns The button.
 */
export function MoveDeadline({ document, stage }: MoveDeadlineProps) {
    const { t } = useLingui();
    const [open, setOpen] = useState(false);
    return (
        <>
            <Button variant="secondary" size="sm" icon={CalendarClock} onClick={() => setOpen(true)}>
                {stage.dueAt ? t`Змінити строк` : t`Встановити строк`}
            </Button>
            {/* A saved deadline begins a fresh form. */}
            <DeadlineDialog key={stage.dueAt ?? "none"} document={document} stage={stage} open={open} onClose={() => setOpen(false)} />
        </>
    );
}

/**
 * Asks for the new day and the reason, which the participants are told.
 * @param props The document, its stage and the state of the dialog.
 * @returns The dialog.
 */
function DeadlineDialog({ document, stage, open, onClose }: MoveDeadlineProps & { readonly open: boolean; readonly onClose: () => void }) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const today = kyivDay(new Date());
    const last = dayAfter(today, maxDaysLimit);
    const current = stage.dueAt ? kyivDay(new Date(stage.dueAt)) : "";
    const schema = z.object({
        day: z
            .string()
            .min(1, t`Оберіть новий строк.`)
            .refine((day) => day >= today && day <= last, t`Оберіть день від сьогодні, щонайбільше на рік уперед.`)
            .refine((day) => day !== current, t`Етап уже має такий строк. Оберіть інший день.`),
        reason: z
            .string()
            .trim()
            .min(1, t`Вкажіть причину: її побачать учасники.`)
            .max(maxReasonLength, t`Причина не може бути довшою за ${maxReasonLength} символів.`),
    });
    const { control, register, handleSubmit, formState } = useForm<DeadlineForm>({
        resolver: zodResolver(schema),
        defaultValues: { day: "", reason: "" },
    });

    /**
     * Saves the deadline. When the document has moved on meanwhile, the card shows it as it is now.
     * @param form The form values.
     */
    async function save(form: DeadlineForm): Promise<void> {
        try {
            await deadlinesApi.move(document.id, { submittedAt: document.submittedAt, stage: stage.number }, form);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося змінити строк. Спробуйте ще раз.`), { tone: "error" });
            if (failure instanceof ApiError && failure.status === 409) {
                onClose();
                await refreshDocuments(queryClient);
            }

            return;
        }

        onClose();
        toast(t`Строк змінено`);
        await refreshDocuments(queryClient);
    }

    return (
        <Dialog
            open={open}
            onClose={onClose}
            locked={formState.isSubmitting}
            title={stage.dueAt ? t`Змінити строк етапу?` : t`Встановити строк етапу?`}
            description={t`Усі, на кого зараз чекає документ, отримають сповіщення з новим строком і причиною.`}
        >
            <form className={layout.stack} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
                <Field
                    label={t`Новий строк`}
                    required
                    error={formState.errors.day?.message}
                    hint={t`Останній день, до кінця якого потрібно діяти.`}
                >
                    {(ids) => (
                        <Controller
                            control={control}
                            name="day"
                            render={({ field }) => (
                                <DatePicker {...ids} value={field.value} min={today} max={last} onChange={field.onChange} />
                            )}
                        />
                    )}
                </Field>
                <Field label={t`Причина`} required error={formState.errors.reason?.message}>
                    {(ids) => <Textarea {...ids} {...register("reason")} maxLength={maxReasonLength} />}
                </Field>
                <DialogActions>
                    <Button variant="secondary" disabled={formState.isSubmitting} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" icon={CalendarClock} busy={formState.isSubmitting}>
                        {t`Зберегти строк`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
