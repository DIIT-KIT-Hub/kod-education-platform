import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft, Eye, Info, Network, Save } from "lucide-react";
import { useRef } from "react";
import { Controller, useForm, useWatch } from "react-hook-form";
import { Link, useNavigate, useParams } from "react-router";
import { z } from "zod";
import { isRefusal } from "@/shared/api/loadErrors";
import { describeError } from "@/shared/api/problem";
import type { UnitDetailsDto, UnitOptionDto, UnitTypeItemDto } from "@/shared/api/schema";
import { isEdrpou } from "@/shared/lib/edrpou";
import { EditedRecord, readAgain, StaleRecord } from "@/shared/ui/EditedRecord";
import { useEditedRecord } from "@/shared/lib/editedRecord";
import { useUnsavedChanges } from "@/shared/lib/unsavedChanges";
import { useViewParams } from "@/shared/lib/viewParams";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { Checkbox } from "@/shared/ui/Checkbox";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Field } from "@/shared/ui/Field";
import { PageHeader } from "@/shared/ui/PageHeader";
import { Select } from "@/shared/ui/Select";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { adminApi, adminKeys, unitOptionsQuery, unitQuery, unitTypesQuery } from "@/features/admin/api/adminApi";
import { useAdminCrumbs } from "@/shared/session/useAdminCrumbs";
import styles from "./admin.module.css";

/**
 * Creates a unit or an organization (`?top=true`, `?parent=`) or changes one.
 * @returns The page.
 */
export function UnitEditorPage() {
    const { t } = useLingui();
    const { id } = useParams();
    const hub = useAdminCrumbs();
    const existing = useQuery({ ...unitQuery(id ?? ""), enabled: id !== undefined, meta: { loadErrors: "refusal-is-content" } });
    const options = useQuery(unitOptionsQuery);
    const types = useQuery(unitTypesQuery);

    if (options.isPending || types.isPending || (id !== undefined && existing.isPending)) {
        return <SkeletonPage variant="form" />;
    }

    // A failed refresh keeps the form and what was typed in it: only a refusal, or data that never came, takes its place.
    if (isRefusal(existing.error) || (id !== undefined && !existing.data) || !options.data || !types.data) {
        // What does not exist or is out of reach is the page's own state; the reason of another failure is a toast.
        return (
            <>
                <PageHeader title={t`Підрозділ`} breadcrumbs={[...hub, { text: t`Організації та підрозділи`, to: "/admin/units" }]} />
                {isRefusal(existing.error) && (
                    <Card>
                        <EmptyState
                            icon={Network}
                            title={t`Підрозділ не знайдено`}
                            text={t`Підрозділ не існує, або у Вас немає до нього доступу.`}
                        >
                            <ButtonLink to="/admin/units" icon={ArrowLeft}>
                                {t`До структури`}
                            </ButtonLink>
                        </EmptyState>
                    </Card>
                )}
            </>
        );
    }

    const [units, unitTypes] = [options.data, types.data];
    return (
        <EditedRecord key={id ?? "new"} latest={existing.data ?? null} reload={() => readAgain(existing.refetch, (unit) => unit)}>
            {(unit) => <UnitForm existing={unit} units={units} types={unitTypes} />}
        </EditedRecord>
    );
}

/**
 * Props of {@link UnitForm}.
 */
interface UnitFormProps {
    readonly existing: UnitDetailsDto | null;
    readonly units: readonly UnitOptionDto[];
    readonly types: readonly UnitTypeItemDto[];
}

/**
 * The unit form.
 * @param props The unit and the choices.
 * @returns The form.
 */
function UnitForm({ existing, units, types }: UnitFormProps) {
    const { t } = useLingui();
    const edited = useEditedRecord();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const [params] = useViewParams();
    const hub = useAdminCrumbs();
    const leaving = useRef(false);
    const cabinetWide = hasPermission(useCurrentUser(), Permissions.administrationAll);
    const top = existing === null && params.get("top") === "true";
    // The server moves nothing to the top level or from it: an organization has a database of its own.
    const isRoot = existing?.parentId === null;
    const canBeTopLevel = existing ? isRoot : cabinetWide;

    // A unit of an organization the user does not manage, or a new organization without the cabinet-wide permission.
    const notice = existing
        ? existing.canManage
            ? null
            : t`Підрозділ належить організації, структурою якої Ви не керуєте, тому його можна лише переглянути.`
        : top && !cabinetWide
          ? t`Організації верхнього рівня створює лише адміністратор усіх організацій. Ви можете додавати підрозділи й дочірні організації у своїх організаціях.`
          : null;
    const readOnly = notice !== null;

    const parentFromAddress = units.find((unit) => unit.id === params.get("parent"))?.id;
    const defaultParent = top ? "" : (parentFromAddress ?? units[0]?.id ?? "");
    const defaultType = types.find((type) => type.isOrganization === (defaultParent === ""))?.id ?? "";

    const schema = z.object({
        name: z
            .string()
            .trim()
            .min(1, t`Вкажіть назву.`)
            .max(256),
        shortName: z.string().trim().max(64),
        code: z
            .string()
            .trim()
            .min(1, t`Вкажіть код.`)
            .max(32)
            .regex(/^[A-Za-z0-9_-]+$/u, t`Лише латинські літери, цифри, «-» та «_».`),
        typeId: z.string().min(1, t`Оберіть тип.`),
        parentId: z.string(),
        edrpou: z
            .string()
            .trim()
            .refine((code) => code === "" || isEdrpou(code), t`Перевірте код: 8 цифр, остання — контрольна.`),
        sortOrder: z.number({ error: t`Вкажіть число.` }).int(),
        isActive: z.boolean(),
    });

    const { register, control, handleSubmit, formState } = useForm({
        resolver: zodResolver(schema),
        defaultValues: {
            name: existing?.name ?? "",
            shortName: existing?.shortName ?? "",
            code: existing?.code ?? "",
            typeId: existing?.type.id ?? defaultType,
            parentId: existing ? (existing.parentId ?? "") : defaultParent,
            edrpou: existing?.edrpou ?? "",
            sortOrder: existing?.sortOrder ?? 0,
            isActive: existing?.isActive ?? true,
        },
    });
    const { isDirty } = formState;
    const [typeId, parentId] = useWatch({ control, name: ["typeId", "parentId"] });
    // Only an organization has a code of the state register; a new one of its own database gets it once it is created.
    const isOrganization = types.find((type) => type.id === typeId)?.isOrganization === true;
    const hasEdrpou = isOrganization && (existing !== null || parentId !== "");
    useUnsavedChanges(() => !leaving.current && isDirty);

    /**
     * Saves the unit.
     * @param values The form values.
     */
    async function save(values: z.infer<typeof schema>): Promise<void> {
        const command = {
            code: values.code,
            name: values.name,
            shortName: values.shortName || null,
            typeId: values.typeId,
            parentId: values.parentId || null,
            sortOrder: values.sortOrder,
            isActive: values.isActive,
            // Left out, the server keeps what it has; an empty one takes the code off.
            edrpou: hasEdrpou ? values.edrpou : null,
        };
        try {
            if (existing) {
                await adminApi.updateUnit(existing.id, { ...command, revision: existing.revision });
            } else {
                await adminApi.createUnit(command);
            }

            leaving.current = true;
            if (!existing && command.parentId === null) {
                // A new organization is created in the background: its page follows the progress.
                await queryClient.invalidateQueries({ queryKey: adminKeys.all });
                toast(t`Організацію зареєстровано. Сервер створює її базу даних — це може тривати кілька хвилин.`);
                await navigate(`/admin/organizations/${command.code.trim().toUpperCase()}`, { replace: true });
                return;
            }

            await queryClient.invalidateQueries({ queryKey: adminKeys.all });
            await queryClient.invalidateQueries({ queryKey: ["structure"] });
            toast(t`Підрозділ збережено`);
            await navigate("/admin/units", { replace: true });
        } catch (failure) {
            if (edited?.refused(failure)) {
                return;
            }

            toast(describeError(failure, t`Не вдалося зберегти підрозділ. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    // Organization types first, then the levels inside organizations.
    const typeOptions = [...types]
        .sort((a, b) => Number(b.isOrganization) - Number(a.isOrganization))
        .map((type) => ({ value: type.id, label: type.isOrganization ? `${type.name} · ${t`організація`}` : type.name }));
    const parentOptions = [
        ...(canBeTopLevel ? [{ value: "", label: t`— немає (організація верхнього рівня) —` }] : []),
        ...(isRoot ? [] : units)
            .filter((unit) => unit.id !== existing?.id)
            .map((unit) => ({ value: unit.id, label: unit.name, depth: unit.depth })),
    ];

    return (
        <>
            <PageHeader
                title={existing ? existing.name : top ? t`Нова організація` : t`Новий підрозділ`}
                breadcrumbs={[
                    ...hub,
                    { text: t`Організації та підрозділи`, to: "/admin/units" },
                    { text: existing ? t`Редагування` : top ? t`Нова організація` : t`Новий підрозділ` },
                ]}
                actions={
                    existing && (
                        <ButtonLink to={`/structure/${existing.id}`} variant="secondary" icon={Eye}>
                            {t`Переглянути`}
                        </ButtonLink>
                    )
                }
            />

            <StaleRecord title={t`Підрозділ змінено в іншому місці`} />
            <form className={layout.split} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
                <div className={layout.stackLg}>
                    {notice && (
                        <Alert tone="outline" icon={Info}>
                            {notice}
                        </Alert>
                    )}
                    <Card>
                        <fieldset className={styles.formGrid} disabled={readOnly}>
                            <Field label={t`Повна назва`} required error={formState.errors.name?.message} className={styles.full}>
                                {(ids) => <TextInput {...ids} {...register("name")} maxLength={256} />}
                            </Field>
                            <Field label={t`Скорочена назва`}>
                                {(ids) => <TextInput {...ids} {...register("shortName")} maxLength={64} />}
                            </Field>
                            <Field
                                label={t`Код`}
                                required
                                hint={t`Латиниця, цифри, «-», «_». Унікальний серед усіх організацій; використовується в імпорті.`}
                                error={formState.errors.code?.message}
                            >
                                {(ids) => <TextInput {...ids} {...register("code")} className={styles.mono} maxLength={32} />}
                            </Field>
                            {hasEdrpou && (
                                <Field
                                    label={t`Код ЄДРПОУ`}
                                    hint={t`Потрібен для електронної печатки: сервер звіряє його з кодом у сертифікаті печатки.`}
                                    error={formState.errors.edrpou?.message}
                                >
                                    {(ids) => (
                                        <TextInput
                                            {...ids}
                                            {...register("edrpou")}
                                            className={styles.mono}
                                            inputMode="numeric"
                                            maxLength={8}
                                        />
                                    )}
                                </Field>
                            )}
                            <Field
                                label={t`Тип`}
                                required
                                error={formState.errors.typeId?.message}
                                hint={
                                    cabinetWide && (
                                        <>
                                            {t`Немає потрібного типу?`}{" "}
                                            <Link className={layout.link} to="/admin/unit-types/new">
                                                {t`Додайте його`}
                                            </Link>
                                        </>
                                    )
                                }
                            >
                                {(ids) => (
                                    <Controller
                                        control={control}
                                        name="typeId"
                                        render={({ field }) => (
                                            <Select
                                                {...ids}
                                                ref={field.ref}
                                                value={field.value}
                                                onChange={field.onChange}
                                                onBlur={field.onBlur}
                                                disabled={readOnly}
                                                placeholder={t`Оберіть тип`}
                                                options={typeOptions}
                                            />
                                        )}
                                    />
                                )}
                            </Field>
                            <Field
                                label={t`Батьківський підрозділ`}
                                hint={
                                    canBeTopLevel
                                        ? t`Без батьківського підрозділу — окрема організація верхнього рівня.`
                                        : t`Лише підрозділи організацій, структурою яких Ви керуєте.`
                                }
                            >
                                {(ids) => (
                                    <Controller
                                        control={control}
                                        name="parentId"
                                        render={({ field }) => (
                                            <Select
                                                {...ids}
                                                ref={field.ref}
                                                value={field.value}
                                                onChange={field.onChange}
                                                onBlur={field.onBlur}
                                                disabled={readOnly}
                                                options={parentOptions}
                                            />
                                        )}
                                    />
                                )}
                            </Field>
                            <Field label={t`Порядок відображення`} error={formState.errors.sortOrder?.message}>
                                {(ids) => <TextInput {...ids} {...register("sortOrder", { valueAsNumber: true })} type="number" />}
                            </Field>
                            <div className={styles.full}>
                                <Checkbox {...register("isActive")} hint={t`Неактивні підрозділи зберігаються для історії документів.`}>
                                    {t`Активний`}
                                </Checkbox>
                            </div>
                        </fieldset>
                    </Card>
                </div>
                {!readOnly && (
                    <div className={styles.side}>
                        <Card>
                            <Button type="submit" block icon={Save} busy={formState.isSubmitting}>
                                {t`Зберегти`}
                            </Button>
                        </Card>
                    </div>
                )}
            </form>
        </>
    );
}
