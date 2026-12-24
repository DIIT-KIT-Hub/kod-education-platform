import { zodResolver } from "@hookform/resolvers/zod";
import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { KeyRound } from "lucide-react";
import { Controller, useForm } from "react-hook-form";
import { z } from "zod";
import { describeError } from "@/shared/api/problem";
import type { ApiKeyOptionsDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Checkbox } from "@/shared/ui/Checkbox";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Select } from "@/shared/ui/Select";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { integrationsApi } from "@/features/integrations/api/integrationsApi";
import { CheckGroup } from "./CheckGroup";

/** The longest name of a key or a webhook (matches ApiKey.NameMaxLength and WebhookSubscription.NameMaxLength). */
const maxNameLength = 64;

/** The permission every other one on documents needs (ApiKeyScopes on the server). */
const viewDocuments = "documents.view";

/**
 * Props of {@link ApiKeyDialog}.
 */
export interface ApiKeyDialogProps {
    /** Whether it is shown. */
    readonly open: boolean;
    /** What a key may be given. */
    readonly options: ApiKeyOptionsDto;
    /** Called when the person gives it up. */
    readonly onClose: () => void;
    /** Called with the new key. */
    readonly onCreated: (token: string) => void;
}

/**
 * The dialog of a new API key.
 * @param props The props.
 * @returns The dialog.
 */
export function ApiKeyDialog({ open, options, onClose, onCreated }: ApiKeyDialogProps) {
    const { t } = useLingui();
    return (
        <Dialog
            open={open}
            onClose={onClose}
            title={t`Новий ключ API`}
            description={t`З ним програма працює з кабінетом від Вашого імені — лише в цій організації та в межах обраних дозволів.`}
        >
            {open && <ApiKeyForm options={options} onClose={onClose} onCreated={onCreated} />}
        </Dialog>
    );
}

/**
 * Names a lifetime in days. Built outside the component: the React Compiler renames a variable whose name another one
 * of the component has, which changes the identifier of the message.
 * @param days The days.
 * @returns The text.
 */
function lifetimeOf(days: number): MessageDescriptor {
    return msg`Днів: ${days}`;
}

/**
 * The form of a new API key.
 * @param props What a key may be given, and what to call at the end.
 * @returns The form.
 */
function ApiKeyForm({ options, onClose, onCreated }: Omit<ApiKeyDialogProps, "open">) {
    const { t } = useLingui();
    const longest = options.longestLifetimeDays;
    const lifetimes = [
        { days: 30, label: t`30 днів` },
        { days: 90, label: t`90 днів` },
        { days: 180, label: t`180 днів` },
        { days: 365, label: t`1 рік` },
    ].filter(({ days }) => days <= longest);
    for (const days of new Set([options.defaultLifetimeDays, longest])) {
        if (!lifetimes.some((item) => item.days === days)) {
            lifetimes.push({ days, label: t(lifetimeOf(days)) });
        }
    }

    const schema = z.object({
        name: z
            .string()
            .trim()
            .min(1, t`Назвіть ключ, щоб потім упізнати його в списку.`)
            .max(maxNameLength),
        scopes: z
            .array(z.string())
            .min(1, t`Оберіть хоча б один дозвіл.`)
            .refine((scopes) => scopes.includes(viewDocuments) || !scopes.some((scope) => scope.startsWith("documents.")), {
                error: t`Дозволи на документи працюють лише разом із переглядом документів. Додайте його.`,
            }),
        lifetimeDays: z.number(),
    });
    const { register, control, handleSubmit, formState } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { name: "", scopes: [] as string[], lifetimeDays: options.defaultLifetimeDays },
    });
    const { errors, isSubmitting } = formState;

    /**
     * Creates the key.
     * @param values The form values.
     */
    async function create(values: z.infer<typeof schema>): Promise<void> {
        try {
            onCreated(await integrationsApi.createKey(values));
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося створити ключ. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    return (
        <form className={layout.stackLg} noValidate onSubmit={(event) => void handleSubmit(create)(event)}>
            <Field label={t`Назва ключа`} hint={t`Наприклад, назва програми, якій він потрібен.`} error={errors.name?.message} required>
                {(ids) => <TextInput {...ids} {...register("name")} maxLength={maxNameLength} autoComplete="off" data-initial-focus />}
            </Field>
            <CheckGroup legend={t`Що дозволено ключу`} error={errors.scopes?.message}>
                {options.scopes.map((scope) => (
                    <Checkbox key={scope.code} {...register("scopes")} value={scope.code} hint={scope.description}>
                        {scope.title}
                    </Checkbox>
                ))}
            </CheckGroup>
            <Controller
                control={control}
                name="lifetimeDays"
                render={({ field }) => (
                    <Field label={t`Строк дії`} hint={t`Після цього ключ перестане працювати сам.`}>
                        {(ids) => (
                            <Select
                                {...ids}
                                ref={field.ref}
                                value={String(field.value)}
                                onChange={(value) => field.onChange(Number(value))}
                                onBlur={field.onBlur}
                                options={lifetimes
                                    .toSorted((left, right) => left.days - right.days)
                                    .map(({ days, label }) => ({ value: String(days), label }))}
                            />
                        )}
                    </Field>
                )}
            />
            <DialogActions>
                <Button variant="secondary" onClick={onClose} disabled={isSubmitting}>
                    {t`Скасувати`}
                </Button>
                <Button type="submit" icon={KeyRound} busy={isSubmitting}>
                    {t`Створити ключ`}
                </Button>
            </DialogActions>
        </form>
    );
}
