import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { Bug, CircleHelp, KeyRound, Lightbulb, MoreHorizontal, Send, type LucideIcon } from "lucide-react";
import { useRef, useState } from "react";
import { Controller, useForm } from "react-hook-form";
import { useNavigate } from "react-router";
import { z } from "zod";
import { describeError } from "@/shared/api/problem";
import type { TicketCategory, TicketPriority } from "@/shared/api/schema";
import { ticketCategoryNames, ticketPriorityNames } from "@/shared/i18n/display";
import { useUnsavedChanges } from "@/shared/lib/unsavedChanges";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { Field } from "@/shared/ui/Field";
import { Icon } from "@/shared/ui/Icon";
import { PageHeader } from "@/shared/ui/PageHeader";
import { Segmented } from "@/shared/ui/Segmented";
import { Textarea } from "@/shared/ui/Textarea";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { ticketApi, ticketKeys } from "@/features/tickets/api/ticketsApi";
import { FilePicker } from "@/features/tickets/components/FilePicker";
import styles from "@/features/tickets/components/tickets.module.css";

/**
 * The icons of the categories.
 */
const categoryIcons: Record<TicketCategory, LucideIcon> = {
    Bug: Bug,
    Suggestion: Lightbulb,
    Question: CircleHelp,
    Access: KeyRound,
    Other: MoreHorizontal,
};

/**
 * A new request in one column, in the order it is thought of: what it is about, the subject, the description, the files
 * and how urgent it is.
 * @returns The page.
 */
export function NewTicketPage() {
    const { t } = useLingui();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const [files, setFiles] = useState<readonly File[]>([]);

    const schema = z.object({
        category: z.enum(["Bug", "Suggestion", "Question", "Access", "Other"]),
        priority: z.enum(["Low", "Normal", "High", "Critical"]),
        subject: z
            .string()
            .trim()
            .min(1, t`Вкажіть тему.`)
            .max(200, t`Тема задовга.`),
        description: z
            .string()
            .trim()
            .min(1, t`Опишіть звернення.`)
            .min(10, t`Опишіть звернення докладніше.`)
            .max(10_000, t`Опис задовгий.`),
    });

    const { register, control, handleSubmit, formState, getValues } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { category: "Bug" as TicketCategory, priority: "Normal" as TicketPriority, subject: "", description: "" },
    });

    // What was written or attached is lost on leaving, unless it was sent; a chosen category alone is not worth a question.
    const sent = useRef(false);
    useUnsavedChanges(() => !sent.current && (files.length > 0 || getValues(["subject", "description"]).join("").trim().length > 0));

    /**
     * Sends the request and opens it.
     * @param values The form values.
     */
    async function submit(values: z.infer<typeof schema>): Promise<void> {
        try {
            const { id } = await ticketApi.submit({ ...values, files });
            sent.current = true;
            await queryClient.invalidateQueries({ queryKey: ticketKeys.all });
            toast(t`Звернення надіслано`);
            await navigate(`/requests/${id}`, { replace: true });
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося надіслати звернення. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    return (
        <>
            <PageHeader title={t`Нове звернення`} breadcrumbs={[{ text: t`Підтримка`, to: "/requests" }, { text: t`Нове звернення` }]} />

            <form className={styles.form} noValidate onSubmit={(event) => void handleSubmit(submit)(event)}>
                <Card title={t`Про що звернення?`}>
                    <Controller
                        control={control}
                        name="category"
                        render={({ field }) => (
                            <div className={styles.categories} role="radiogroup" aria-label={t`Категорія`}>
                                {(Object.keys(ticketCategoryNames) as TicketCategory[]).map((category) => (
                                    <label key={category} className={styles.category}>
                                        <input
                                            type="radio"
                                            name={field.name}
                                            value={category}
                                            checked={field.value === category}
                                            onChange={() => field.onChange(category)}
                                        />
                                        <Icon icon={categoryIcons[category]} />
                                        <span>{t(ticketCategoryNames[category])}</span>
                                    </label>
                                ))}
                            </div>
                        )}
                    />
                </Card>
                <Card>
                    <div className={layout.stackLg}>
                        <Field label={t({ message: "Тема", context: "ticket" })} required error={formState.errors.subject?.message}>
                            {(ids) => (
                                <TextInput
                                    {...ids}
                                    {...register("subject")}
                                    maxLength={200}
                                    placeholder={t`Наприклад: не завантажується файл документа`}
                                />
                            )}
                        </Field>
                        <Field
                            label={t`Опис`}
                            required
                            hint={t`Що Ви робили, що очікували побачити і що сталося натомість. Для помилки — кроки, щоб її повторити.`}
                            error={formState.errors.description?.message}
                        >
                            {(ids) => <Textarea {...ids} {...register("description")} rows={8} maxLength={10_000} />}
                        </Field>
                        <div>
                            <span className={styles.label}>{t`Вкладення`}</span>
                            <FilePicker files={files} onChange={setFiles} disabled={formState.isSubmitting} />
                        </div>
                        <div>
                            {/* The group names itself for a screen reader. */}
                            <span className={styles.label} aria-hidden="true">
                                {t`Пріоритет`}
                            </span>
                            <Controller
                                control={control}
                                name="priority"
                                render={({ field }) => (
                                    <Segmented
                                        label={t`Пріоритет`}
                                        value={field.value}
                                        onChange={field.onChange}
                                        options={(Object.keys(ticketPriorityNames) as TicketPriority[]).map((priority) => ({
                                            value: priority,
                                            label: t(ticketPriorityNames[priority]),
                                        }))}
                                    />
                                )}
                            />
                        </div>
                        <div className={styles.submit}>
                            <Button type="submit" icon={Send} busy={formState.isSubmitting}>
                                {t`Надіслати звернення`}
                            </Button>
                            <span className={[layout.textSm, layout.muted].join(" ")}>
                                {t`Звернення побачить служба підтримки кабінету. Про відповідь Ви дізнаєтеся зі сповіщення.`}
                            </span>
                        </div>
                    </div>
                </Card>
            </form>
        </>
    );
}
