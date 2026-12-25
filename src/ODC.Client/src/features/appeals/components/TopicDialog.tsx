import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { Save } from "lucide-react";
import { useForm } from "react-hook-form";
import { z } from "zod";
import { ApiError, describeError } from "@/shared/api/problem";
import type { AppealTopicDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Checkbox } from "@/shared/ui/Checkbox";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { appealTopicsApi } from "@/features/appeals/api/appealCatalogsApi";
import { refreshAppeals } from "@/features/appeals/api/appealsApi";

/** The longest name of a topic (matches AppealTopic.NameMaxLength). */
const maxName = 150;

/** The greatest place in the list (matches AppealTopic.MaxSortOrder). */
const maxSortOrder = 10_000;

/**
 * Props of {@link TopicDialog}.
 */
export interface TopicDialogProps {
    /** The topic; null for a new one. */
    readonly topic: AppealTopicDto | null;
    /** Whether the dialog is shown. */
    readonly open: boolean;
    /** Closes it. */
    readonly onClose: () => void;
}

/**
 * Adds a topic of appeals or changes one.
 * @param props The props.
 * @returns The dialog.
 */
export function TopicDialog({ topic, open, onClose }: TopicDialogProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const schema = z.object({
        name: z
            .string()
            .trim()
            .min(1, t`Вкажіть назву тематики.`)
            .max(maxName),
        sortOrder: z
            .string()
            .trim()
            .refine((text) => /^\d+$/.test(text) && Number(text) <= maxSortOrder, t`Вкажіть ціле число від 0 до ${maxSortOrder}.`),
        isActive: z.boolean(),
    });
    const { register, handleSubmit, formState, setError } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { name: topic?.name ?? "", sortOrder: String(topic?.sortOrder ?? 0), isActive: topic?.isActive ?? true },
    });

    /**
     * Saves the topic.
     * @param form The form values.
     */
    async function save(form: z.infer<typeof schema>): Promise<void> {
        const body = { name: form.name, sortOrder: Number(form.sortOrder) };
        try {
            // A new topic is always active.
            await (topic ? appealTopicsApi.update(topic.id, { ...body, isActive: form.isActive }) : appealTopicsApi.create(body));
        } catch (failure) {
            const message = describeError(failure, t`Не вдалося зберегти тематику. Спробуйте ще раз.`);
            if (failure instanceof ApiError && failure.code === "appeal_topic_taken") {
                setError("name", { message }, { shouldFocus: true });
                return;
            }

            toast(message, { tone: "error" });
            return;
        }

        toast(t`Тематику збережено`);
        await refreshAppeals(queryClient);
        onClose();
    }

    return (
        <Dialog
            open={open}
            onClose={onClose}
            locked={formState.isSubmitting}
            title={topic ? t`Редагування тематики` : t`Нова тематика`}
        >
            <form className={layout.stack} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
                <Field label={t`Назва`} required error={formState.errors.name?.message}>
                    {(ids) => <TextInput {...ids} {...register("name")} maxLength={maxName} autoComplete="off" />}
                </Field>
                <Field label={t`Порядок у списку`} hint={t`Менші числа йдуть першими.`} error={formState.errors.sortOrder?.message}>
                    {(ids) => <TextInput {...ids} {...register("sortOrder")} inputMode="numeric" maxLength={5} />}
                </Field>
                {topic && (
                    <Checkbox {...register("isActive")} hint={t`Неактивну тематику не можна обрати для нового звернення.`}>
                        {t`Активна`}
                    </Checkbox>
                )}
                <DialogActions>
                    <Button variant="secondary" disabled={formState.isSubmitting} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" icon={Save} busy={formState.isSubmitting}>
                        {t`Зберегти тематику`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
