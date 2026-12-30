import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Save } from "lucide-react";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { z } from "zod";
import { describeError } from "@/shared/api/problem";
import type { WebhookDto } from "@/shared/api/schema";
import { useEditedRecord, useTouched } from "@/shared/lib/editedRecord";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Checkbox } from "@/shared/ui/Checkbox";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { EditedRecord, readAgain, StaleRecord } from "@/shared/ui/EditedRecord";
import { Field } from "@/shared/ui/Field";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { integrationKeys, integrationsApi, webhooksQuery } from "@/features/integrations/api/integrationsApi";
import { webhookEvents } from "@/features/integrations/lib/display";
import { isWebhookAddress, maxAddressLength } from "@/features/integrations/lib/webhookAddress";
import { CheckGroup } from "./CheckGroup";

/** The longest name of a webhook (matches WebhookSubscription.NameMaxLength). */
const maxNameLength = 64;

/**
 * Props of {@link WebhookDialog}.
 */
export interface WebhookDialogProps {
    /** The webhook being changed, "new" for a new one, or null while the dialog is closed. */
    readonly webhook: WebhookDto | "new" | null;
    /** Called when the form is done with. */
    readonly onClose: () => void;
    /** Called with the secret of a new webhook. */
    readonly onCreated: (secret: string) => void;
}

/**
 * The dialog of a new or changed webhook.
 * @param props The props.
 * @returns The dialog.
 */
export function WebhookDialog({ webhook, onClose, onCreated }: WebhookDialogProps) {
    const { t } = useLingui();
    // An answer under way must still find its form, so the dialog closes only after it.
    const [saving, setSaving] = useState(false);
    const { refetch } = useQuery(webhooksQuery);
    const existing = webhook === "new" ? null : webhook;
    return (
        <Dialog open={webhook !== null} onClose={onClose} title={webhook === "new" ? t`Новий вебхук` : t`Змінити вебхук`} locked={saving}>
            {webhook !== null && (
                <EditedRecord
                    key={existing?.id ?? "new"}
                    latest={existing}
                    reload={() => readAgain(refetch, (all) => all.find(({ id }) => id === existing?.id))}
                >
                    {(record) => <WebhookForm existing={record} onClose={onClose} onCreated={onCreated} onSaving={setSaving} />}
                </EditedRecord>
            )}
        </Dialog>
    );
}

/**
 * Props of {@link WebhookForm}.
 */
interface WebhookFormProps extends Omit<WebhookDialogProps, "webhook"> {
    /** The webhook being changed, or null for a new one. */
    readonly existing: WebhookDto | null;
    /** Called when a request begins (true) and once it is answered (false). */
    readonly onSaving: (isSaving: boolean) => void;
}

/**
 * The form of a webhook.
 * @param props The webhook being changed (null for a new one) and what to call at the end.
 * @returns The form.
 */
function WebhookForm({ existing, onClose, onCreated, onSaving }: WebhookFormProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const schema = z.object({
        name: z
            .string()
            .trim()
            .min(1, t`Вкажіть назву.`)
            .max(maxNameLength),
        url: z
            .string()
            .trim()
            .refine(isWebhookAddress, {
                error: t`Вкажіть адресу, що починається з https:// і містить доменне ім'я. IP-адреси та внутрішні імена не підходять.`,
            }),
        events: z.array(z.string()).min(1, t`Оберіть хоча б одну подію.`),
        isActive: z.boolean(),
    });
    const { register, handleSubmit, formState } = useForm({
        resolver: zodResolver(schema),
        mode: "onTouched",
        defaultValues: {
            name: existing?.name ?? "",
            url: existing?.url ?? "",
            events: [...(existing?.events ?? [])],
            isActive: existing?.isActive ?? true,
        },
    });
    const { errors, isDirty, isSubmitting } = formState;
    const edited = useEditedRecord();
    useTouched(() => isDirty);

    /**
     * Saves the webhook.
     * @param values The form values.
     */
    async function save(values: z.infer<typeof schema>): Promise<void> {
        onSaving(true);
        try {
            if (existing) {
                await integrationsApi.updateWebhook(existing.id, values, existing.revision);
                onSaving(false);
                toast(t`Вебхук збережено`);
                onClose();
            } else {
                const secret = await integrationsApi.createWebhook(values);
                onSaving(false);
                onCreated(secret);
            }

            await queryClient.invalidateQueries({ queryKey: integrationKeys.webhooks });
        } catch (failure) {
            onSaving(false);
            if (edited?.refused(failure)) {
                return;
            }

            toast(describeError(failure, t`Не вдалося зберегти вебхук. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    return (
        <form className={layout.stackLg} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
            <StaleRecord title={t`Вебхук змінено в іншому місці`} />
            <Field label={t`Назва`} error={errors.name?.message} required>
                {(ids) => <TextInput {...ids} {...register("name")} maxLength={maxNameLength} autoComplete="off" data-initial-focus />}
            </Field>
            <Field label={t`Адреса`} hint={t`Сюди кабінет надсилатиме події.`} error={errors.url?.message} required>
                {(ids) => (
                    <TextInput
                        {...ids}
                        {...register("url")}
                        type="url"
                        inputMode="url"
                        maxLength={maxAddressLength}
                        placeholder="https://"
                        autoComplete="off"
                        spellCheck={false}
                    />
                )}
            </Field>
            <CheckGroup legend={t`Про що повідомляти`} error={errors.events?.message}>
                {webhookEvents.map((event) => (
                    <Checkbox key={event.name} {...register("events")} value={event.name} hint={event.name}>
                        {t(event.title)}
                    </Checkbox>
                ))}
            </CheckGroup>
            <Checkbox {...register("isActive")} hint={t`Вимкнений вебхук не отримує нових подій.`}>
                {t`Увімкнено`}
            </Checkbox>
            <DialogActions>
                <Button variant="secondary" onClick={onClose} disabled={isSubmitting}>
                    {t`Скасувати`}
                </Button>
                <Button type="submit" icon={Save} busy={isSubmitting}>
                    {existing ? t`Зберегти` : t`Створити вебхук`}
                </Button>
            </DialogActions>
        </form>
    );
}
