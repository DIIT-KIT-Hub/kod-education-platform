import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { KeyRound } from "lucide-react";
import { Controller, useForm } from "react-hook-form";
import { z } from "zod";
import { describeError } from "@/shared/api/problem";
import type { ScimOptionsDto, ScimTokenDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Select } from "@/shared/ui/Select";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { scimApi } from "@/features/integrations/api/scimApi";

/** The longest name of a connection (matches ScimConnection.NameMaxLength). */
const maxNameLength = 64;

/**
 * Props of {@link ScimDialog}.
 */
export interface ScimDialogProps {
    /** Whether it is shown. */
    readonly open: boolean;
    /** What a connection may give. */
    readonly options: ScimOptionsDto;
    /** Called when the person gives it up. */
    readonly onClose: () => void;
    /** Called with the token of the new connection. */
    readonly onCreated: (token: ScimTokenDto) => void;
}

/**
 * The dialog of a new provisioning connection.
 * @param props The props.
 * @returns The dialog.
 */
export function ScimDialog({ open, options, onClose, onCreated }: ScimDialogProps) {
    const { t } = useLingui();
    return (
        <Dialog
            open={open}
            onClose={onClose}
            title={t`Нове з'єднання SCIM`}
            description={t`Система організації створюватиме облікові записи й надаватиме кожному одну посаду — в обраному підрозділі та з обраною роллю.`}
        >
            {open && <ScimForm options={options} onClose={onClose} onCreated={onCreated} />}
        </Dialog>
    );
}

/**
 * The form of a new connection.
 * @param props What a connection may give, and what to call at the end.
 * @returns The form.
 */
function ScimForm({ options, onClose, onCreated }: Omit<ScimDialogProps, "open">) {
    const { t } = useLingui();
    const lifetimes = [...new Set([30, 90, 180, 365, options.defaultLifetimeDays, options.longestLifetimeDays])]
        .filter((days) => days <= options.longestLifetimeDays)
        .toSorted((left, right) => left - right);
    const schema = z.object({
        name: z
            .string()
            .trim()
            .min(1, t`Назвіть з'єднання, щоб потім упізнати його в списку.`)
            .max(maxNameLength),
        unitId: z.string().min(1, t`Оберіть підрозділ.`),
        roleId: z.string().min(1, t`Оберіть роль.`),
        lifetimeDays: z.string(),
    });
    const { register, control, handleSubmit, formState } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { name: "", unitId: "", roleId: "", lifetimeDays: String(options.defaultLifetimeDays) },
    });
    const { errors, isSubmitting } = formState;

    /**
     * Creates the connection.
     * @param values The form values.
     */
    async function create(values: z.infer<typeof schema>): Promise<void> {
        try {
            onCreated(await scimApi.create({ ...values, lifetimeDays: Number(values.lifetimeDays) }));
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося створити з'єднання. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    const choices = [
        {
            name: "unitId" as const,
            label: t`Підрозділ`,
            hint: t`У ньому з'являтимуться нові працівники. Перевести їх можна пізніше.`,
            placeholder: t`Оберіть підрозділ`,
            required: true,
            values: options.units.map((unit) => ({ value: unit.id, label: unit.name })),
        },
        {
            name: "roleId" as const,
            label: t`Роль`,
            hint: t`Ролей, які керують людьми або діють в усьому кабінеті, тут немає: їх надає лише адміністратор.`,
            placeholder: t`Оберіть роль`,
            required: true,
            values: options.roles.map((role) => ({ value: role.id, label: role.name })),
        },
        {
            name: "lifetimeDays" as const,
            label: t`Строк дії токена`,
            hint: t`Коли він мине, система організації втратить доступ, доки Ви не видасте новий токен.`,
            placeholder: undefined,
            required: false,
            values: lifetimes.map((days) => ({ value: String(days), label: t`Днів: ${days}` })),
        },
    ];

    return (
        <form className={layout.stackLg} noValidate onSubmit={(event) => void handleSubmit(create)(event)}>
            <Field label={t`Назва з'єднання`} hint={t`Наприклад, назва системи, з якої приходять працівники.`} error={errors.name?.message} required>
                {(ids) => <TextInput {...ids} {...register("name")} maxLength={maxNameLength} autoComplete="off" data-initial-focus />}
            </Field>
            {choices.map((choice) => (
                <Controller
                    key={choice.name}
                    control={control}
                    name={choice.name}
                    render={({ field }) => (
                        <Field label={choice.label} hint={choice.hint} error={errors[choice.name]?.message} required={choice.required}>
                            {(ids) => (
                                <Select
                                    {...ids}
                                    ref={field.ref}
                                    value={field.value}
                                    onChange={field.onChange}
                                    onBlur={field.onBlur}
                                    {...(choice.placeholder === undefined ? {} : { placeholder: choice.placeholder })}
                                    options={choice.values}
                                />
                            )}
                        </Field>
                    )}
                />
            ))}
            <DialogActions>
                <Button variant="secondary" onClick={onClose} disabled={isSubmitting}>
                    {t`Скасувати`}
                </Button>
                <Button type="submit" icon={KeyRound} busy={isSubmitting}>
                    {t`Створити з'єднання`}
                </Button>
            </DialogActions>
        </form>
    );
}
