import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft, Info, Layers, Save, Trash2 } from "lucide-react";
import { useRef, useState } from "react";
import { Controller, useForm } from "react-hook-form";
import { useNavigate, useParams } from "react-router";
import { z } from "zod";
import { isRefusal } from "@/shared/api/loadErrors";
import { describeError } from "@/shared/api/problem";
import type { UnitTypeItemDto } from "@/shared/api/schema";
import { unitTypeIcons } from "@/shared/lib/unitTypeIcons";
import { EditedRecord, readAgain, StaleRecord } from "@/shared/ui/EditedRecord";
import { useEditedRecord } from "@/shared/lib/editedRecord";
import { useUnsavedChanges } from "@/shared/lib/unsavedChanges";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Badge } from "@/shared/ui/Badge";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { Checkbox } from "@/shared/ui/Checkbox";
import { confirm } from "@/shared/ui/ConfirmHost";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Field } from "@/shared/ui/Field";
import { Icon } from "@/shared/ui/Icon";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { Textarea } from "@/shared/ui/Textarea";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { adminApi, adminKeys, unitTypeQuery } from "@/features/admin/api/adminApi";
import { useAdminCrumbs } from "@/shared/session/useAdminCrumbs";
import styles from "./admin.module.css";

/**
 * Creates or changes a unit type.
 * @returns The page.
 */
export function UnitTypeEditorPage() {
    const { t } = useLingui();
    const { id } = useParams();
    const hub = useAdminCrumbs();
    const existing = useQuery({ ...unitTypeQuery(id ?? ""), enabled: id !== undefined, meta: { loadErrors: "refusal-is-content" } });

    if (id !== undefined && existing.isPending) {
        return <SkeletonPage variant="form" />;
    }

    // A failed refresh keeps the form and what was typed in it: only a refusal, or data that never came, takes its place.
    if (isRefusal(existing.error) || (id !== undefined && !existing.data)) {
        // What does not exist or is out of reach is the page's own state; the reason of another failure is a toast.
        return (
            <>
                <PageHeader
                    title={t`Тип підрозділу`}
                    breadcrumbs={[
                        ...hub,
                        { text: t`Організації та підрозділи`, to: "/admin/units" },
                        { text: t`Типи підрозділів`, to: "/admin/unit-types" },
                    ]}
                />
                {isRefusal(existing.error) && (
                    <Card>
                        <EmptyState icon={Layers} title={t`Тип підрозділу не знайдено`} text={t`Можливо, його вже видалено.`}>
                            <ButtonLink to="/admin/unit-types" icon={ArrowLeft}>
                                {t`До типів підрозділів`}
                            </ButtonLink>
                        </EmptyState>
                    </Card>
                )}
            </>
        );
    }

    return (
        <EditedRecord key={id ?? "new"} latest={existing.data ?? null} reload={() => readAgain(existing.refetch, (type) => type)}>
            {(type) => <UnitTypeForm existing={type} />}
        </EditedRecord>
    );
}

/**
 * The unit type form.
 * @param props The type being changed, or null for a new one.
 * @returns The form.
 */
function UnitTypeForm({ existing }: { readonly existing: UnitTypeItemDto | null }) {
    const { t } = useLingui();
    const edited = useEditedRecord();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const cabinetWide = hasPermission(useCurrentUser(), Permissions.administrationAll);
    const hub = useAdminCrumbs();
    const leaving = useRef(false);
    const [deleting, setDeleting] = useState(false);

    const schema = z.object({
        name: z
            .string()
            .trim()
            .min(1, t`Вкажіть назву.`)
            .max(128),
        code: z
            .string()
            .trim()
            .min(1, t`Вкажіть код.`)
            .max(32)
            .regex(/^[A-Za-z0-9_-]+$/u, t`Лише латинські літери, цифри, «-» та «_».`),
        description: z.string().trim().max(512),
        icon: z.string(),
        isOrganization: z.boolean(),
        sortOrder: z.number({ error: t`Вкажіть число.` }).int(),
    });

    const { register, control, handleSubmit, formState } = useForm({
        resolver: zodResolver(schema),
        defaultValues: {
            name: existing?.name ?? "",
            code: existing?.code ?? "",
            description: existing?.description ?? "",
            icon: existing?.icon ?? "folder-tree",
            isOrganization: existing?.isOrganization ?? false,
            sortOrder: existing?.sortOrder ?? 100,
        },
    });
    const { isDirty } = formState;
    useUnsavedChanges(() => !leaving.current && isDirty);

    /**
     * Saves the type.
     * @param values The form values.
     */
    async function save(values: z.infer<typeof schema>): Promise<void> {
        const command = { ...values, description: values.description || null };
        try {
            if (existing) {
                await adminApi.updateUnitType(existing.id, { ...command, revision: existing.revision });
            } else {
                await adminApi.createUnitType(command);
            }

            leaving.current = true;
            await queryClient.invalidateQueries({ queryKey: adminKeys.all });
            await queryClient.invalidateQueries({ queryKey: ["structure"] });
            toast(t`Тип підрозділу збережено`);
            await navigate("/admin/unit-types", { replace: true });
        } catch (failure) {
            if (edited?.refused(failure)) {
                return;
            }

            toast(describeError(failure, t`Не вдалося зберегти тип підрозділу. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    /**
     * Deletes the type after a confirmation.
     */
    async function remove(): Promise<void> {
        if (!existing || !(await confirm({ title: t`Видалити тип підрозділу?`, confirmText: t`Видалити`, danger: true }))) {
            return;
        }

        setDeleting(true);
        try {
            await adminApi.deleteUnitType(existing.id);
            leaving.current = true;
            // Nothing is read again yet: this page still shows the deleted type, and its answer would be "not found".
            await queryClient.invalidateQueries({ queryKey: adminKeys.all, refetchType: "none" });
            toast(t`Тип підрозділу видалено`);
            await navigate("/admin/unit-types", { replace: true });
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося виконати дію. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setDeleting(false);
        }
    }

    return (
        <>
            <PageHeader
                title={existing?.name ?? t`Новий тип підрозділу`}
                breadcrumbs={[
                    ...hub,
                    { text: t`Організації та підрозділи`, to: "/admin/units" },
                    { text: t`Типи підрозділів`, to: "/admin/unit-types" },
                    { text: existing ? t`Редагування` : t`Новий тип підрозділу` },
                ]}
            >
                {existing && (
                    <div className={layout.cluster}>
                        <Badge tone="dashed">
                            <span className={layout.mono}>{existing.code}</span>
                        </Badge>
                        <Badge>{t`Підрозділів: ${existing.unitCount}`}</Badge>
                    </div>
                )}
            </PageHeader>

            <StaleRecord title={t`Тип підрозділу змінено в іншому місці`} />
            <form className={layout.split} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
                <fieldset className={[styles.fieldset, layout.stackLg].join(" ")} disabled={!cabinetWide}>
                    {!cabinetWide && (
                        <Alert tone="outline" icon={Info}>
                            {t`Каталог типів спільний для всіх організацій кабінету, тому змінювати його може лише адміністратор усіх організацій.`}
                        </Alert>
                    )}
                    <Card>
                        <div className={styles.formGrid}>
                            <Field
                                label={t`Назва`}
                                required
                                hint={t`Як рівень називається у Вашій організації: «Департамент», «Кафедра», «Відділення», «Цех»…`}
                                error={formState.errors.name?.message}
                            >
                                {(ids) => <TextInput {...ids} {...register("name")} maxLength={128} />}
                            </Field>
                            <Field label={t`Код`} required hint={t`Латиниця, цифри, «-», «_».`} error={formState.errors.code?.message}>
                                {(ids) => (
                                    <TextInput
                                        {...ids}
                                        {...register("code")}
                                        className={styles.mono}
                                        maxLength={32}
                                        placeholder="WORKSHOP"
                                    />
                                )}
                            </Field>
                            <Field label={t`Опис`} className={styles.full}>
                                {(ids) => <Textarea {...ids} {...register("description")} maxLength={512} rows={2} />}
                            </Field>
                            <Field label={t`Порядок у списках`} error={formState.errors.sortOrder?.message}>
                                {(ids) => <TextInput {...ids} {...register("sortOrder", { valueAsNumber: true })} type="number" />}
                            </Field>
                            <div className={styles.full}>
                                <Checkbox
                                    {...register("isOrganization")}
                                    hint={t`Підрозділи цього типу можуть стояти на верхньому рівні структури й визначають межі дозволу «Документи організації». Підходить для компанії, установи, навчального чи медичного закладу, фонду, дочірнього підприємства.`}
                                >
                                    {t`Це організація`}
                                </Checkbox>
                            </div>
                        </div>
                    </Card>
                    <Card title={t`Іконка`}>
                        <Controller
                            control={control}
                            name="icon"
                            render={({ field }) => (
                                <div className={styles.icons} role="radiogroup" aria-label={t`Іконка`}>
                                    {Object.entries(unitTypeIcons).map(([name, icon]) => (
                                        <label key={name} className={styles.icon} title={name}>
                                            <input
                                                type="radio"
                                                name={field.name}
                                                value={name}
                                                checked={field.value === name}
                                                aria-label={name}
                                                onChange={() => field.onChange(name)}
                                            />
                                            <Icon icon={icon} />
                                        </label>
                                    ))}
                                </div>
                            )}
                        />
                    </Card>
                </fieldset>
                {cabinetWide && (
                    <div className={styles.side}>
                        <Card>
                            <div className={layout.stack}>
                                <Button type="submit" block icon={Save} busy={formState.isSubmitting} disabled={deleting}>
                                    {t`Зберегти`}
                                </Button>
                                {existing && (
                                    <Button
                                        variant="dangerQuiet"
                                        block
                                        icon={Trash2}
                                        busy={deleting}
                                        disabled={formState.isSubmitting || existing.unitCount > 0}
                                        onClick={() => void remove()}
                                    >
                                        {t`Видалити тип`}
                                    </Button>
                                )}
                                {existing && existing.unitCount > 0 && (
                                    <span className={[layout.textSm, layout.muted].join(" ")}>
                                        {t`Тип можна видалити, коли жоден підрозділ його не має.`}
                                    </span>
                                )}
                            </div>
                        </Card>
                    </div>
                )}
            </form>
        </>
    );
}
