import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft, Save, ShieldX, Trash2 } from "lucide-react";
import { useRef, useState } from "react";
import { useForm } from "react-hook-form";
import { useNavigate, useParams } from "react-router";
import { z } from "zod";
import { isRefusal } from "@/shared/api/loadErrors";
import { describeError } from "@/shared/api/problem";
import type { PermissionDto, RoleDetailsDto } from "@/shared/api/schema";
import { EditedRecord, readAgain, StaleRecord } from "@/shared/ui/EditedRecord";
import { useEditedRecord } from "@/shared/lib/editedRecord";
import { useUnsavedChanges } from "@/shared/lib/unsavedChanges";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { Checkbox } from "@/shared/ui/Checkbox";
import { confirm } from "@/shared/ui/ConfirmHost";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Field } from "@/shared/ui/Field";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { Textarea } from "@/shared/ui/Textarea";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { adminApi, adminKeys, permissionsQuery, roleQuery } from "@/features/admin/api/adminApi";
import { PermissionModules } from "@/features/admin/components/PermissionModules";
import { useAdminCrumbs } from "@/shared/session/useAdminCrumbs";
import styles from "./admin.module.css";

/**
 * Creates or changes a role and its permissions.
 * @returns The page.
 */
export function RoleEditorPage() {
    const { t } = useLingui();
    const { id } = useParams();
    const hub = useAdminCrumbs();
    const existing = useQuery({ ...roleQuery(id ?? ""), enabled: id !== undefined, meta: { loadErrors: "refusal-is-content" } });
    const permissions = useQuery(permissionsQuery);

    if (permissions.isPending || (id !== undefined && existing.isPending)) {
        return <SkeletonPage variant="form" />;
    }

    // A failed refresh keeps the form and what was typed in it: only a refusal, or data that never came, takes its place.
    if (isRefusal(existing.error) || (id !== undefined && !existing.data) || !permissions.data) {
        // What does not exist or is out of reach is the page's own state; the reason of another failure is a toast.
        return (
            <>
                <PageHeader title={t`Роль`} breadcrumbs={[...hub, { text: t`Ролі`, to: "/admin/roles" }]} />
                {isRefusal(existing.error) && (
                    <Card>
                        <EmptyState icon={ShieldX} title={t`Роль не знайдено`} text={t`Можливо, її вже видалено.`}>
                            <ButtonLink to="/admin/roles" icon={ArrowLeft}>
                                {t`До ролей`}
                            </ButtonLink>
                        </EmptyState>
                    </Card>
                )}
            </>
        );
    }

    const catalog = permissions.data;
    return (
        <EditedRecord key={id ?? "new"} latest={existing.data ?? null} reload={() => readAgain(existing.refetch, (role) => role)}>
            {(role) => <RoleForm existing={role} catalog={catalog} />}
        </EditedRecord>
    );
}

/**
 * Props of {@link RoleForm}.
 */
interface RoleFormProps {
    readonly existing: RoleDetailsDto | null;
    readonly catalog: readonly PermissionDto[];
}

/**
 * Whether two sets of permissions differ.
 * @param granted The ticked ones.
 * @param saved The saved ones.
 * @returns Whether anything was granted or withdrawn.
 */
function differ(granted: ReadonlySet<string>, saved: readonly string[]): boolean {
    return granted.size !== new Set(saved).size || saved.some((code) => !granted.has(code));
}

/**
 * The role form: the permission matrix and the role's name.
 * @param props The role and the permission catalog.
 * @returns The form.
 */
function RoleForm({ existing, catalog }: RoleFormProps) {
    const { t } = useLingui();
    const edited = useEditedRecord();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const hub = useAdminCrumbs();
    const leaving = useRef(false);
    const [granted, setGranted] = useState<ReadonlySet<string>>(() => new Set(existing?.permissions ?? []));
    const [deleting, setDeleting] = useState(false);
    const readOnly = existing?.isAdministrator === true;

    const schema = z.object({
        code: z
            .string()
            .trim()
            .min(1, t`Вкажіть код ролі.`)
            .max(64)
            .regex(/^[a-z0-9-]+$/u, t`Лише малі латинські літери, цифри та «-».`),
        name: z
            .string()
            .trim()
            .min(1, t`Вкажіть назву ролі.`)
            .max(128),
        description: z.string().trim().max(512),
        isLeadership: z.boolean(),
    });

    const { register, handleSubmit, formState } = useForm({
        resolver: zodResolver(schema),
        defaultValues: {
            code: existing?.code ?? "",
            name: existing?.name ?? "",
            description: existing?.description ?? "",
            isLeadership: existing?.isLeadership ?? false,
        },
    });
    const { isDirty } = formState;
    useUnsavedChanges(() => !leaving.current && (isDirty || differ(granted, existing?.permissions ?? [])));

    /**
     * Grants or withdraws a permission.
     * @param code The permission.
     * @param on Whether it is granted.
     */
    function toggle(code: string, on: boolean): void {
        setGranted((current) => {
            const next = new Set(current);
            if (on) {
                next.add(code);
            } else {
                next.delete(code);
            }

            return next;
        });
    }

    /**
     * Saves the role.
     * @param values The form values.
     */
    async function save(values: z.infer<typeof schema>): Promise<void> {
        const command = { ...values, description: values.description || null, permissions: [...granted] };
        try {
            if (existing) {
                await adminApi.updateRole(existing.id, { ...command, revision: existing.revision });
            } else {
                await adminApi.createRole(command);
            }

            leaving.current = true;
            await queryClient.invalidateQueries({ queryKey: adminKeys.all });
            toast(t`Роль збережено`);
            await navigate("/admin/roles", { replace: true });
        } catch (failure) {
            if (edited?.refused(failure)) {
                return;
            }

            toast(describeError(failure, t`Не вдалося зберегти роль. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    /**
     * Deletes the role after a confirmation.
     */
    async function remove(): Promise<void> {
        if (!existing || !(await confirm({ title: t`Видалити роль?`, confirmText: t`Видалити`, danger: true }))) {
            return;
        }

        setDeleting(true);
        try {
            await adminApi.deleteRole(existing.id);
            leaving.current = true;
            // Nothing is read again yet: this page still shows the deleted role, and its answer would be "not found".
            await queryClient.invalidateQueries({ queryKey: adminKeys.all, refetchType: "none" });
            toast(t`Роль видалено`);
            await navigate("/admin/roles", { replace: true });
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося виконати дію. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setDeleting(false);
        }
    }

    return (
        <>
            <PageHeader
                title={existing?.name ?? t`Нова роль`}
                subtitle={readOnly ? t`Системний адміністратор завжди має всі дозволи.` : t`Позначте дозволи, які надає роль.`}
                breadcrumbs={[...hub, { text: t`Ролі`, to: "/admin/roles" }, { text: existing ? t`Налаштування` : t`Нова роль` }]}
            >
                {existing && (
                    <div className={layout.cluster}>
                        <Badge tone="dashed">
                            <span className={layout.mono}>{existing.code}</span>
                        </Badge>
                        <Badge>{t`Користувачів: ${existing.userCount}`}</Badge>
                    </div>
                )}
            </PageHeader>

            <StaleRecord title={t`Роль змінено в іншому місці`} />
            <form className={layout.split} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
                <div className={layout.stackLg}>
                    <Card title={t`Роль`}>
                        <div className={layout.stack}>
                            {!existing && (
                                <Field
                                    label={t`Код`}
                                    required
                                    hint={t`Малі латинські літери, цифри, «-». Використовується в імпорті.`}
                                    error={formState.errors.code?.message}
                                >
                                    {(ids) => (
                                        <TextInput
                                            {...ids}
                                            {...register("code")}
                                            className={styles.mono}
                                            maxLength={64}
                                            placeholder="team-lead"
                                        />
                                    )}
                                </Field>
                            )}
                            <Field label={t`Назва`} required error={formState.errors.name?.message}>
                                {(ids) => <TextInput {...ids} {...register("name")} maxLength={128} />}
                            </Field>
                            <Field label={t`Опис`}>
                                {(ids) => <Textarea {...ids} {...register("description")} maxLength={512} rows={3} />}
                            </Field>
                            <Checkbox
                                {...register("isLeadership")}
                                hint={t`Працівників із цією роллю показано першими у складі підрозділу з позначкою «Керівник».`}
                            >
                                {t`Керівна посада`}
                            </Checkbox>
                        </div>
                    </Card>
                    {/* The administrator's role has every permission: a list of boxes nobody can change would say nothing more. */}
                    {!readOnly && (
                        <Card title={t`Дозволи`}>
                            <fieldset className={styles.fieldset} aria-label={t`Дозволи`}>
                                <PermissionModules permissions={catalog}>
                                    {(permission) => (
                                        <Checkbox
                                            key={permission.code}
                                            checked={granted.has(permission.code)}
                                            onChange={(event) => toggle(permission.code, event.target.checked)}
                                            hint={permission.description}
                                        >
                                            {permission.title || permission.code}
                                        </Checkbox>
                                    )}
                                </PermissionModules>
                            </fieldset>
                        </Card>
                    )}
                </div>

                <div className={styles.side}>
                    <Card>
                        <div className={layout.stack}>
                            <Button type="submit" block icon={Save} busy={formState.isSubmitting} disabled={deleting}>
                                {t`Зберегти`}
                            </Button>
                            {existing && !existing.isSystem && (
                                <Button
                                    variant="dangerQuiet"
                                    block
                                    icon={Trash2}
                                    busy={deleting}
                                    disabled={formState.isSubmitting || existing.userCount > 0}
                                    onClick={() => void remove()}
                                >
                                    {t`Видалити роль`}
                                </Button>
                            )}
                            {existing && !existing.isSystem && existing.userCount > 0 && (
                                <span className={[layout.textSm, layout.muted].join(" ")}>
                                    {t`Роль можна видалити, коли її не має жоден користувач у жодній організації.`}
                                </span>
                            )}
                        </div>
                    </Card>
                </div>
            </form>
        </>
    );
}
