import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import {
    Ban,
    Briefcase,
    Camera,
    Check,
    ArrowLeft,
    FileWarning,
    Info,
    KeyRound,
    Lock,
    LockOpen,
    LogOut,
    MailQuestion,
    Plus,
    Save,
    Send,
    ShieldCheck,
    Smartphone,
    Trash2,
    UserX,
} from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { useForm } from "react-hook-form";
import { useNavigate, useParams } from "react-router";
import { z } from "zod";
import { isFullEmailAddress } from "@/shared/lib/emailAddress";
import { revealTop } from "@/shared/lib/reveal";
import { hasTaxNumberCheckDigit } from "@/shared/lib/taxNumber";
import { EditedRecord, readAgain, StaleRecord } from "@/shared/ui/EditedRecord";
import { useEditedRecord } from "@/shared/lib/editedRecord";
import { useUnsavedChanges } from "@/shared/lib/unsavedChanges";
import { isRefusal } from "@/shared/api/loadErrors";
import { describeError } from "@/shared/api/problem";
import type { PermissionDto, RoleOptionDto, UnitOptionDto, UserDetailsDto } from "@/shared/api/schema";
import { formatDateTime } from "@/shared/i18n/format";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import { AbsencesCard } from "@/shared/absences/AbsencesCard";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Avatar } from "@/shared/ui/Avatar";
import { Badge } from "@/shared/ui/Badge";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { Checkbox } from "@/shared/ui/Checkbox";
import { confirm } from "@/shared/ui/ConfirmHost";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { Disclosure } from "@/shared/ui/Disclosure";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Field } from "@/shared/ui/Field";
import { PageHeader } from "@/shared/ui/PageHeader";
import { Select } from "@/shared/ui/Select";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { adminApi, adminKeys, permissionsQuery, userQuery, userRolesQuery, userUnitsQuery } from "@/features/admin/api/adminApi";
import { PermissionModules } from "@/features/admin/components/PermissionModules";
import { ProvisionedBy } from "@/features/admin/components/ProvisionedBy";
import { hasTaxNumberCard, TaxNumberCard } from "@/features/admin/components/TaxNumberCard";
import { UserSignInLinks } from "@/features/admin/components/UserSignInLinks";
import { useAdminCrumbs } from "@/shared/session/useAdminCrumbs";
import styles from "./admin.module.css";

/**
 * Creates an account or changes one: personal data, positions, individual permissions and account security.
 * @returns The page.
 */
export function UserEditorPage() {
    const { t } = useLingui();
    const { id } = useParams();
    const user = useCurrentUser();
    const hub = useAdminCrumbs();
    const canEditOverrides = hasPermission(user, Permissions.rolesManage);
    const existing = useQuery({ ...userQuery(id ?? ""), enabled: id !== undefined, meta: { loadErrors: "refusal-is-content" } });
    const units = useQuery(userUnitsQuery(true));
    const roles = useQuery(userRolesQuery);
    const permissions = useQuery({ ...permissionsQuery, enabled: canEditOverrides });

    if (units.isPending || roles.isPending || (canEditOverrides && permissions.isPending) || (id !== undefined && existing.isPending)) {
        return <SkeletonPage variant="form" />;
    }

    // A failed refresh keeps the form and what was typed in it: only a refusal, or data that never came, takes its place.
    if (
        isRefusal(existing.error) ||
        (id !== undefined && !existing.data) ||
        !units.data ||
        !roles.data ||
        (canEditOverrides && !permissions.data)
    ) {
        // What does not exist or is out of reach is the page's own state; the reason of another failure is a toast.
        return (
            <>
                <PageHeader title={t`Обліковий запис`} breadcrumbs={[...hub, { text: t`Користувачі`, to: "/admin/users" }]} />
                {isRefusal(existing.error) && (
                    <Card>
                        <EmptyState
                            icon={UserX}
                            title={t`Користувача не знайдено`}
                            text={t`Обліковий запис не існує, або у Вас немає до нього доступу.`}
                        >
                            <ButtonLink to="/admin/users" icon={ArrowLeft}>
                                {t`До користувачів`}
                            </ButtonLink>
                        </EmptyState>
                    </Card>
                )}
            </>
        );
    }

    const [unitChoices, roleChoices] = [units.data, roles.data];
    return (
        <EditedRecord key={id ?? "new"} latest={existing.data ?? null} reload={() => readAgain(existing.refetch, (account) => account)}>
            {(account) => (
                <UserForm
                    existing={account}
                    units={unitChoices}
                    roles={roleChoices}
                    catalog={canEditOverrides ? (permissions.data ?? []) : []}
                />
            )}
        </EditedRecord>
    );
}

/**
 * A position in the form.
 */
interface PositionRow {
    /** A key of the row (new rows have no unit yet). */
    readonly key: string;
    readonly unitId: string;
    readonly roleId: string;
    readonly title: string;
    readonly isPrimary: boolean;
    /** Whether the administrator manages the position's organization. */
    readonly isManaged: boolean;
    /** The unit, organization and role of a position the administrator does not manage. */
    readonly description?: string;
}

/**
 * A position to fill in.
 * @param isPrimary Whether it is the main one.
 * @returns The row.
 */
function emptyPosition(isPrimary: boolean): PositionRow {
    return { key: crypto.randomUUID(), unitId: "", roleId: "", title: "", isPrimary, isManaged: true };
}

/**
 * The positions without one of them. The main position passes on to the first of those the administrator manages, so an
 * account never stays without one unnoticed.
 * @param rows The positions.
 * @param key The row to take away.
 * @returns The rest.
 */
function withoutPosition(rows: readonly PositionRow[], key: string): readonly PositionRow[] {
    const rest = rows.filter((row) => row.key !== key);
    const heir = rest.some((row) => row.isPrimary) ? undefined : rest.find((row) => row.isManaged);
    return heir ? rest.map((row) => (row === heir ? { ...row, isPrimary: true } : row)) : rest;
}

/**
 * Brings a position into view with the focus on its first empty choice (the unit, then the role).
 * @param list The list of positions.
 * @param index The position among those the administrator manages.
 */
function showPosition(list: HTMLElement | null, index: number): void {
    const row = list?.querySelectorAll("fieldset")[index];
    const choices = [...(row?.querySelectorAll<HTMLElement>("[role=combobox]") ?? [])];
    const empty = choices.find((choice) => choice.dataset.empty !== undefined) ?? choices[0];
    empty?.focus({ preventScroll: true });
    revealTop(row);
}

/** The individual setting of a permission. */
type Override = "inherit" | "grant" | "deny";

/**
 * Props of {@link UserForm}.
 */
interface UserFormProps {
    readonly existing: UserDetailsDto | null;
    readonly units: readonly UnitOptionDto[];
    readonly roles: readonly RoleOptionDto[];
    /** The permission catalog; empty when the administrator may not set individual permissions. */
    readonly catalog: readonly PermissionDto[];
}

/**
 * The positions of a loaded account as form rows.
 * @param details The account.
 * @returns The rows.
 */
function positionRows(details: UserDetailsDto | null): PositionRow[] {
    return (details?.positions ?? []).map((position, index) => ({
        key: `${index}:${position.unitId}:${position.roleId}`,
        unitId: position.unitId,
        roleId: position.roleId,
        title: position.title ?? "",
        isPrimary: position.isPrimary,
        isManaged: position.isManaged,
        description: [
            position.unitName,
            ...(position.organization.id === position.unitId ? [] : [position.organization.name]),
            position.roleName,
        ].join(" · "),
    }));
}

/**
 * The individual permissions of a loaded account.
 * @param details The account.
 * @returns The settings by permission code.
 */
function overridesOf(details: UserDetailsDto | null): ReadonlyMap<string, Override> {
    return new Map<string, Override>([
        ...(details?.grantedPermissions ?? []).map((code) => [code, "grant"] as const),
        ...(details?.deniedPermissions ?? []).map((code) => [code, "deny"] as const),
    ]);
}

/**
 * What of the form lives outside react-hook-form, as one text: two texts are equal when nothing was changed.
 * @param positions The positions.
 * @param overrides The individual permissions.
 * @returns The text.
 */
function choicesKey(positions: readonly PositionRow[], overrides: ReadonlyMap<string, Override>): string {
    const settings = [...overrides].map(([code, value]) => `${code}=${value}`).sort((a, b) => (a < b ? -1 : 1));
    return JSON.stringify([positions.map((row) => [row.unitId, row.roleId, row.title, row.isPrimary]), settings]);
}

/** The personal data of the form. */
type PersonalData = Readonly<Record<"lastName" | "firstName" | "middleName" | "phoneNumber" | "taxNumber" | "email", string>>;

/**
 * The personal data of an account as the form shows it.
 * @param details The account.
 * @returns The data.
 */
function personalData(details: UserDetailsDto | null): PersonalData {
    return {
        lastName: details?.lastName ?? "",
        firstName: details?.firstName ?? "",
        middleName: details?.middleName ?? "",
        phoneNumber: details?.phoneNumber ?? "",
        taxNumber: details?.taxNumber ?? "",
        email: details?.email ?? "",
    };
}

/**
 * Whether an account has the personal data that was saved.
 * @param details The account.
 * @param values The saved data.
 * @returns True when nothing differs.
 */
function holds(details: UserDetailsDto, values: PersonalData): boolean {
    const data = personalData(details);
    return (Object.keys(data) as (keyof PersonalData)[]).every((key) => data[key] === values[key]);
}

/**
 * The account form.
 * @param props The account and the choices.
 * @returns The page content.
 */
function UserForm({ existing, units, roles, catalog }: UserFormProps) {
    const { t } = useLingui();
    const edited = useEditedRecord();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const user = useCurrentUser();
    const hub = useAdminCrumbs();
    const canManage = hasPermission(user, Permissions.usersManage);
    const canSecurity = hasPermission(user, Permissions.usersSecurity);
    const canEditAccount = existing?.canEditAccount ?? canManage;
    const canEditPositions = existing?.canEditPositions ?? canManage;
    // Who may change nothing here reads the card: facts, not a form that does not answer.
    const readOnly = existing !== null && !canEditAccount && !canEditPositions;
    const [positions, setPositions] = useState<readonly PositionRow[]>(() => (existing ? positionRows(existing) : [emptyPosition(true)]));
    // Whether saving was refused for a position without a unit or a role: such fields say so from then on.
    const [positionsChecked, setPositionsChecked] = useState(false);
    const positionList = useRef<HTMLDivElement>(null);
    const positionCount = useRef(positions.length);

    // A new position stands under the others, away from the button that added it.
    useEffect(() => {
        const added = positions.length > positionCount.current;
        positionCount.current = positions.length;
        if (added) {
            showPosition(positionList.current, positions.filter((position) => position.isManaged).length - 1);
        }
    }, [positions]);
    const [overrides, setOverrides] = useState<ReadonlyMap<string, Override>>(() => overridesOf(existing));
    // The positions and the permissions as they are saved, to tell whether leaving would lose something.
    const [savedChoices, setSavedChoices] = useState(() => choicesKey(positions, overrides));
    const leaving = useRef(false);
    const [busy, setBusy] = useState(false);
    const primaryIsForeign = positions.some((position) => !position.isManaged && position.isPrimary);
    const effective = new Set(existing?.effectivePermissions ?? []);
    // The server tells that a number is there, not which one, to whoever may not change the account as a whole.
    const numberHidden = existing !== null && existing.hasTaxNumber && existing.taxNumber === null;
    // An empty field nobody may fill here says that there is no number.
    const numberMissing = existing !== null && !existing.hasTaxNumber && !canEditAccount;
    // One's own address, password and authenticator change in the profile, which asks for a second factor; the server
    // refuses them here (audit AUTH-01).
    const isOwn = existing !== null && existing.id === user.id;

    const schema = z.object({
        lastName: z
            .string()
            .trim()
            .min(1, t`Вкажіть прізвище.`)
            .max(64),
        firstName: z
            .string()
            .trim()
            .min(1, t`Вкажіть ім'я.`)
            .max(64),
        middleName: z.string().trim().max(64),
        phoneNumber: z
            .string()
            .trim()
            .max(32, t`Вкажіть номер телефону цифрами, наприклад +380 44 123 45 67.`),
        taxNumber: z
            .string()
            .trim()
            .regex(/^(\d{10})?$/, t`РНОКПП має складатися з 10 цифр.`)
            .refine(
                (value) => value === "" || !/^\d{10}$/.test(value) || hasTaxNumberCheckDigit(value),
                t`У РНОКПП помилка: контрольна цифра не збігається. Перевірте номер.`,
            ),
        email: z
            .string()
            .trim()
            .min(1, t`Вкажіть електронну пошту.`)
            .max(256)
            .refine(isFullEmailAddress, t`Вкажіть повну адресу, наприклад name@example.com.`),
    });

    const { register, handleSubmit, formState, reset } = useForm({
        resolver: zodResolver(schema),
        defaultValues: personalData(existing),
    });
    const { isDirty } = formState;
    useUnsavedChanges(() => !leaving.current && (isDirty || choicesKey(positions, overrides) !== savedChoices));

    /**
     * Changes a position.
     * @param key The row.
     * @param change The changed fields.
     */
    function updatePosition(key: string, change: Partial<PositionRow>): void {
        setPositions((rows) => rows.map((row) => (row.key === key ? { ...row, ...change } : row)));
    }

    /**
     * Makes a position the main one.
     * @param key The row.
     */
    function setPrimary(key: string): void {
        setPositions((rows) => rows.map((row) => ({ ...row, isPrimary: row.key === key })));
    }

    /**
     * Sets the individual setting of a permission.
     * @param code The permission.
     * @param value The setting.
     */
    function setOverride(code: string, value: Override): void {
        setOverrides((current) => {
            const next = new Map(current);
            if (value === "inherit") {
                next.delete(code);
            } else {
                next.set(code, value);
            }

            return next;
        });
    }

    /**
     * Loads the account again after a change.
     * @returns A promise that completes when reloaded.
     */
    async function reload(): Promise<void> {
        await queryClient.invalidateQueries({ queryKey: adminKeys.all });
    }

    /**
     * Runs an action and reports its outcome in a notification.
     * @param action The action; returns the success message.
     */
    async function run(action: () => Promise<string>): Promise<void> {
        setBusy(true);
        try {
            toast(await action());
        } catch (failure) {
            if (edited?.refused(failure)) {
                return;
            }

            toast(describeError(failure, t`Не вдалося виконати дію. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setBusy(false);
        }
    }

    /**
     * Saves the account.
     * @param values The personal data.
     */
    async function save(values: z.infer<typeof schema>): Promise<void> {
        if (positions.some((position) => !position.unitId || !position.roleId)) {
            toast(t`Для кожної посади оберіть підрозділ і роль.`, { tone: "warning" });
            setPositionsChecked(true);
            showPosition(
                positionList.current,
                positions.filter((position) => position.isManaged).findIndex((position) => !position.unitId || !position.roleId),
            );
            return;
        }

        const command = {
            email: values.email,
            lastName: values.lastName,
            firstName: values.firstName,
            middleName: values.middleName || null,
            phoneNumber: values.phoneNumber || null,
            taxNumber: values.taxNumber || null,
            positions: positions.map((position) => ({
                unitId: position.unitId,
                roleId: position.roleId,
                title: position.title.trim() || null,
                isPrimary: position.isPrimary,
            })),
            grantedPermissions: [...overrides].filter(([, value]) => value === "grant").map(([code]) => code),
            deniedPermissions: [...overrides].filter(([, value]) => value === "deny").map(([code]) => code),
        };

        await run(async () => {
            if (existing) {
                await adminApi.updateUser(existing.id, { ...command, revision: existing.revision });
                const choices = choicesKey(positions, overrides);
                edited?.saved<UserDetailsDto>(
                    (account) => holds(account, values) && choicesKey(positionRows(account), overridesOf(account)) === choices,
                );
                reset(values);
                setSavedChoices(choices);
                await reload();
                return t`Зміни збережено`;
            }

            const id = await adminApi.createUser(command);
            leaving.current = true;
            await reload();
            await navigate(`/admin/users/${id}`, { replace: true });
            return t`Обліковий запис створено. Користувач отримає лист-запрошення й активує його сам.`;
        });
    }

    /**
     * Blocks or unblocks the account after a confirmation.
     */
    async function toggleActive(): Promise<void> {
        if (!existing) {
            return;
        }

        const activate = !existing.isActive;
        const question = activate ? t`Розблокувати обліковий запис?` : t`Заблокувати обліковий запис?`;
        const text = activate ? undefined : t`Усі сеанси буде завершено.`;
        if (!(await confirm({ title: question, text, confirmText: activate ? t`Розблокувати` : t`Заблокувати`, danger: !activate }))) {
            return;
        }

        await run(async () => {
            await adminApi.setUserActive(existing.id, activate);
            await reload();
            return activate ? t`Обліковий запис розблоковано` : t`Обліковий запис заблоковано`;
        });
    }

    /**
     * Resets the password after a confirmation: the owner chooses a new one through the activation.
     */
    async function resetPassword(): Promise<void> {
        const text = t`Поточний пароль перестане діяти, усі сеанси буде завершено. Користувач отримає лист і задасть новий пароль через активацію. Автентифікатор залишиться, ключі доступу буде видалено.`;
        if (!existing || !(await confirm({ title: t`Скинути пароль?`, text, confirmText: t`Скинути пароль`, danger: true }))) {
            return;
        }

        await run(async () => {
            await adminApi.resetPassword(existing.id);
            await reload();
            return t`Пароль скинуто. Користувач отримає лист з інструкцією.`;
        });
    }

    /**
     * Sends the invitation to activate the account again.
     */
    async function sendInvitation(): Promise<void> {
        if (!existing) {
            return;
        }

        await run(async () => {
            await adminApi.sendInvitation(existing.id);
            return t`Запрошення надіслано на ${existing.email}`;
        });
    }

    /**
     * Resets the authenticator after a confirmation.
     */
    async function resetAuthenticator(): Promise<void> {
        const text = t`Під час наступного входу користувач введе код, який надійде на його електронну пошту, і підключить новий автентифікатор. Ключі доступу буде видалено.`;
        if (!existing || !(await confirm({ title: t`Скинути автентифікатор?`, text, confirmText: t`Скинути автентифікатор` }))) {
            return;
        }

        await run(async () => {
            await adminApi.resetAuthenticator(existing.id);
            await reload();
            return t`Автентифікатор скинуто`;
        });
    }

    /**
     * Ends every session of the user after a confirmation.
     */
    async function revokeSessions(): Promise<void> {
        if (!existing || !(await confirm({ title: t`Завершити всі сеанси користувача?`, confirmText: t`Завершити всі сеанси` }))) {
            return;
        }

        await run(async () => {
            await adminApi.revokeSessions(existing.id);
            await reload();
            return t`Сеанси завершено`;
        });
    }

    /**
     * Lifts the lock wrong passwords and codes left on the sign-in, after a confirmation.
     */
    async function unlockSignIn(): Promise<void> {
        if (
            !existing ||
            !(await confirm({
                title: t`Зняти блокування входу?`,
                text: t`Лічильник невдалих спроб почнеться спочатку. Переконайтеся, що помилявся власник облікового запису, а не хтось інший.`,
                confirmText: t`Зняти блокування входу`,
            }))
        ) {
            return;
        }

        await run(async () => {
            await adminApi.unlockSignIn(existing.id);
            await reload();
            return t`Блокування входу знято`;
        });
    }

    const unitOptions = [
        { value: "", label: t`Оберіть…` },
        ...units.map((unit) => ({ value: unit.id, label: unit.name, depth: unit.depth })),
    ];
    const roleOptions = [{ value: "", label: t`Оберіть…` }, ...roles.map((role) => ({ value: role.id, label: role.name }))];

    // Blocking is the rarest and heaviest action, so it stands last; the way back from it stands first.
    const statusButton = existing && canManage && existing.canEditAccount && (
        <Button
            variant={existing.isActive ? "dangerQuiet" : "primary"}
            block
            icon={existing.isActive ? Ban : Check}
            disabled={busy}
            onClick={() => void toggleActive()}
        >
            {existing.isActive ? t`Заблокувати` : t`Розблокувати`}
        </Button>
    );

    return (
        <>
            <PageHeader
                title={existing?.fullName ?? t`Новий користувач`}
                subtitle={
                    existing
                        ? existing.email
                        : t`Обліковий запис створюється без пароля: користувач отримає лист-запрошення, сам задасть пароль і підключить автентифікатор.`
                }
                breadcrumbs={[
                    ...hub,
                    { text: t`Користувачі`, to: "/admin/users" },
                    { text: existing ? t`Обліковий запис` : t`Новий користувач` },
                ]}
            >
                {existing && (
                    <div className={layout.cluster}>
                        <Avatar name={existing.fullName} photoId={existing.photoId} />
                        {existing.photoId === null && (
                            <Badge tone="dashed" icon={Camera}>
                                {t`Без фото`}
                            </Badge>
                        )}
                        {existing.isActive ? (
                            <Badge tone="outline">{t`Активний`}</Badge>
                        ) : (
                            <Badge tone="danger" icon={Ban}>
                                {t`Заблоковано`}
                            </Badge>
                        )}
                        <Badge tone={existing.twoFactorEnabled ? "outline" : "dashed"} icon={ShieldCheck}>
                            {existing.twoFactorEnabled ? t`2FA увімкнено` : t`2FA не налаштовано`}
                        </Badge>
                        {existing.awaitsActivation && (
                            <Badge tone="dashed" icon={MailQuestion}>
                                {t`Очікує активації`}
                            </Badge>
                        )}
                        {hasSignInLimits(existing) && (
                            <Badge tone="danger" icon={Lock}>
                                {t`Вхід обмежено`}
                            </Badge>
                        )}
                        {!existing.hasTaxNumber && (
                            <Badge tone="dashed" icon={FileWarning}>
                                {t`Без РНОКПП`}
                            </Badge>
                        )}
                    </div>
                )}
            </PageHeader>

            <div className={layout.stackLg}>
                <StaleRecord title={t`Обліковий запис змінено в іншому місці`} />
                {existing && !existing.hasTaxNumber && !readOnly && (
                    <Alert tone="outline" icon={FileWarning} title={t`Не може підписувати документи`}>
                        {canEditAccount
                            ? t`У картці немає РНОКПП, а сервер звіряє його з РНОКПП у сертифікаті ключа. Внесіть номер у поле «РНОКПП» нижче.`
                            : t`У картці немає РНОКПП, а сервер звіряє його з РНОКПП у сертифікаті ключа. Внести номер може адміністратор усіх організацій.`}
                    </Alert>
                )}
                {canEditPositions && !canEditAccount && (
                    <Alert tone="outline" icon={Info} title={t`Обліковий запис кількох організацій`}>
                        {t`Користувач також обіймає посади в організаціях, якими Ви не керуєте. Ви можете змінювати лише його посади у своїх організаціях. Особисті дані, електронну пошту, статус і безпеку облікового запису змінює адміністратор усіх організацій.`}
                    </Alert>
                )}

                <form className={layout.split} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
                    <div className={layout.stackLg}>
                        <Card title={t`Особисті дані`}>
                            {readOnly ? (
                                <PersonalData user={existing} />
                            ) : (
                                <fieldset className={styles.formGrid} disabled={!canEditAccount}>
                                    <Field label={t`Прізвище`} required={canEditAccount} error={formState.errors.lastName?.message}>
                                        {(ids) => <TextInput {...ids} {...register("lastName")} autoComplete="off" maxLength={64} />}
                                    </Field>
                                    <Field label={t`Ім'я`} required={canEditAccount} error={formState.errors.firstName?.message}>
                                        {(ids) => <TextInput {...ids} {...register("firstName")} autoComplete="off" maxLength={64} />}
                                    </Field>
                                    <Field label={t`По батькові`}>
                                        {(ids) => <TextInput {...ids} {...register("middleName")} autoComplete="off" maxLength={64} />}
                                    </Field>
                                    <Field label={t`Телефон`}>
                                        {(ids) => (
                                            <TextInput
                                                {...ids}
                                                {...register("phoneNumber")}
                                                type="tel"
                                                autoComplete="off"
                                                maxLength={32}
                                                placeholder="+380…"
                                            />
                                        )}
                                    </Field>
                                    <Field
                                        label={t`РНОКПП`}
                                        hint={
                                            numberHidden
                                                ? t`Номер внесено. Його бачать лише власник і адміністратор, який може змінювати весь обліковий запис.`
                                                : numberMissing
                                                  ? t`Номер не внесено.`
                                                  : t`Має збігатися з РНОКПП у сертифікаті ключа.`
                                        }
                                        error={formState.errors.taxNumber?.message}
                                        className={styles.full}
                                    >
                                        {(ids) => (
                                            <TextInput
                                                {...ids}
                                                {...register("taxNumber")}
                                                inputMode="numeric"
                                                autoComplete="off"
                                                maxLength={10}
                                            />
                                        )}
                                    </Field>
                                    <Field
                                        label={t`Електронна пошта (логін)`}
                                        required={canEditAccount}
                                        hint={isOwn ? t`Свою адресу змінюйте в профілі: там кабінет перевірить, що це Ви.` : undefined}
                                        error={formState.errors.email?.message}
                                        className={styles.full}
                                    >
                                        {(ids) => (
                                            <TextInput
                                                {...ids}
                                                {...register("email")}
                                                type="email"
                                                inputMode="email"
                                                autoComplete="off"
                                                maxLength={256}
                                                readOnly={isOwn}
                                            />
                                        )}
                                    </Field>
                                </fieldset>
                            )}
                        </Card>

                        <Card
                            title={t`Посади`}
                            subtitle={t`Роль посади визначає дозволи; підрозділ — область доступу до документів і організацію, у якій діють адміністративні дозволи ролі.`}
                            actions={
                                canEditPositions && (
                                    <Button
                                        variant="secondary"
                                        icon={Plus}
                                        onClick={() => setPositions((rows) => [...rows, emptyPosition(!rows.some((row) => row.isPrimary))])}
                                    >
                                        {t`Додати посаду`}
                                    </Button>
                                )
                            }
                        >
                            {positions.length === 0 ? (
                                <EmptyState
                                    icon={Briefcase}
                                    title={t`Посад не призначено`}
                                    text={t`Без посади користувач не матиме доступу до розділів кабінету.`}
                                />
                            ) : (
                                <div ref={positionList} className={styles.positions}>
                                    {positions
                                        .filter((position) => readOnly || !position.isManaged)
                                        .map((position) => (
                                            <div key={position.key} className={styles.foreign}>
                                                <span className={layout.stackSm}>
                                                    <span className={layout.strong}>{position.title || "—"}</span>
                                                    <span className={[layout.textSm, layout.muted].join(" ")}>{position.description}</span>
                                                    {!readOnly && (
                                                        <span className={[layout.textXs, layout.muted].join(" ")}>
                                                            {t`Цю посаду змінює адміністратор організації.`}
                                                        </span>
                                                    )}
                                                </span>
                                                {position.isPrimary && <Badge tone="outline">{t`Основна`}</Badge>}
                                            </div>
                                        ))}
                                    {positions
                                        .filter((position) => !readOnly && position.isManaged)
                                        .map((position) => (
                                            <fieldset
                                                key={position.key}
                                                className={[styles.fieldset, styles.position].join(" ")}
                                                disabled={!canEditPositions}
                                            >
                                                <Field
                                                    label={t`Підрозділ`}
                                                    className={styles.positionUnit}
                                                    error={positionsChecked && !position.unitId ? t`Оберіть підрозділ.` : undefined}
                                                >
                                                    {(ids) => (
                                                        <Select
                                                            {...ids}
                                                            value={position.unitId}
                                                            disabled={!canEditPositions}
                                                            onChange={(value) => updatePosition(position.key, { unitId: value })}
                                                            options={unitOptions}
                                                        />
                                                    )}
                                                </Field>
                                                <Field
                                                    label={t`Роль`}
                                                    className={styles.positionRole}
                                                    error={positionsChecked && !position.roleId ? t`Оберіть роль.` : undefined}
                                                >
                                                    {(ids) => (
                                                        <Select
                                                            {...ids}
                                                            value={position.roleId}
                                                            disabled={!canEditPositions}
                                                            onChange={(value) => updatePosition(position.key, { roleId: value })}
                                                            options={roleOptions}
                                                        />
                                                    )}
                                                </Field>
                                                <Field label={t`Назва посади`} className={styles.positionTitle}>
                                                    {(ids) => (
                                                        <TextInput
                                                            {...ids}
                                                            value={position.title}
                                                            maxLength={128}
                                                            placeholder={t`Доцент`}
                                                            onChange={(event) =>
                                                                updatePosition(position.key, { title: event.target.value })
                                                            }
                                                        />
                                                    )}
                                                </Field>
                                                {(positions.length > 1 || !position.isPrimary) && (
                                                    <div className={styles.positionPrimary}>
                                                        <Checkbox
                                                            radio
                                                            name="primary-position"
                                                            checked={position.isPrimary}
                                                            disabled={primaryIsForeign}
                                                            onChange={() => setPrimary(position.key)}
                                                        >
                                                            {t`Основна`}
                                                        </Checkbox>
                                                    </div>
                                                )}
                                                {canEditPositions && (
                                                    <Button
                                                        className={styles.positionRemove}
                                                        variant="ghost"
                                                        iconOnly
                                                        icon={Trash2}
                                                        onClick={() => setPositions((rows) => withoutPosition(rows, position.key))}
                                                    >
                                                        {t`Прибрати посаду`}
                                                    </Button>
                                                )}
                                            </fieldset>
                                        ))}
                                </div>
                            )}
                        </Card>

                        {catalog.length > 0 && canEditAccount && (
                            <Disclosure
                                icon={ShieldCheck}
                                title={t`Індивідуальні дозволи`}
                                hint={t`Окремі дозволи, які Ви надаєте або забороняєте користувачу незалежно від ролей його посад.`}
                                count={overrides.size || undefined}
                            >
                                <PermissionModules permissions={catalog}>
                                    {(permission) => (
                                        <Field
                                            key={permission.code}
                                            label={permission.title || permission.code}
                                            hint={existing ? (effective.has(permission.code) ? t`Зараз діє` : t`Зараз не діє`) : undefined}
                                        >
                                            {(ids) => (
                                                <Select
                                                    {...ids}
                                                    value={overrides.get(permission.code) ?? "inherit"}
                                                    onChange={(value) => setOverride(permission.code, value as Override)}
                                                    options={[
                                                        { value: "inherit", label: t`За ролями` },
                                                        { value: "grant", label: t`Надати` },
                                                        { value: "deny", label: t`Заборонити` },
                                                    ]}
                                                />
                                            )}
                                        </Field>
                                    )}
                                </PermissionModules>
                            </Disclosure>
                        )}
                    </div>

                    <div className={[layout.stackLg, styles.side].join(" ")}>
                        {(canEditAccount || canEditPositions) && (
                            <Card>
                                <Button type="submit" block icon={Save} busy={busy}>
                                    {existing ? t`Зберегти зміни` : t`Створити обліковий запис`}
                                </Button>
                            </Card>
                        )}

                        {existing && (
                            <Card title={canManage || canSecurity ? t`Безпека облікового запису` : t`Обліковий запис`}>
                                <div className={layout.stack}>
                                    {!existing.isActive && statusButton}
                                    {canSecurity && existing.canManageSecurity && (
                                        <>
                                            {existing.awaitsActivation && existing.isActive && (
                                                <Button
                                                    variant="secondary"
                                                    block
                                                    icon={Send}
                                                    disabled={busy}
                                                    onClick={() => void sendInvitation()}
                                                >
                                                    {t`Надіслати запрошення ще раз`}
                                                </Button>
                                            )}
                                            {!existing.awaitsActivation && !isOwn && (
                                                <Button
                                                    variant="secondary"
                                                    block
                                                    icon={KeyRound}
                                                    disabled={busy}
                                                    onClick={() => void resetPassword()}
                                                >
                                                    {t`Скинути пароль`}
                                                </Button>
                                            )}
                                            {isOwn ? (
                                                <ButtonLink to="/profile/security" variant="secondary" block icon={Smartphone}>
                                                    {t`Змінити свій пароль або автентифікатор`}
                                                </ButtonLink>
                                            ) : (
                                                <Button
                                                    variant="secondary"
                                                    block
                                                    icon={Smartphone}
                                                    disabled={busy}
                                                    onClick={() => void resetAuthenticator()}
                                                >
                                                    {t`Скинути автентифікатор`}
                                                </Button>
                                            )}
                                            <Button
                                                variant="secondary"
                                                block
                                                icon={LogOut}
                                                disabled={busy}
                                                onClick={() => void revokeSessions()}
                                            >
                                                {t`Завершити всі сеанси`}
                                            </Button>
                                            {(existing.lockedOutUntil !== null || existing.newDevicesLockedUntil !== null) && (
                                                <Button
                                                    variant="secondary"
                                                    block
                                                    icon={LockOpen}
                                                    disabled={busy}
                                                    onClick={() => void unlockSignIn()}
                                                >
                                                    {t`Зняти блокування входу`}
                                                </Button>
                                            )}
                                        </>
                                    )}
                                    {existing.isActive && statusButton}
                                </div>
                                {hasSignInLimits(existing) && (
                                    <Alert tone="outline" icon={Lock} title={t`Вхід обмежено після невдалих спроб`}>
                                        {t`У зазначений час обмеження зникне автоматично. «Зняти блокування входу» знімає його одразу, «Надіслати запрошення ще раз» — обмеження активації.`}
                                    </Alert>
                                )}
                                <DescriptionList
                                    items={[
                                        [t`Створено`, formatDateTime(existing.createdAt)],
                                        ...(existing.provisionedBy
                                            ? [
                                                  [
                                                      t`Створено системою організації`,
                                                      <ProvisionedBy source={existing.provisionedBy} />,
                                                  ] as const,
                                              ]
                                            : []),
                                        [t`Останній вхід`, formatDateTime(existing.lastSignInAt)],
                                        ...(!existing.emailConfirmed && !existing.awaitsActivation
                                            ? [[t`Електронна пошта`, t`Не підтверджено власником`] as const]
                                            : []),
                                        ...(existing.lockedOutUntil
                                            ? [[t`Вхід заблоковано до`, formatDateTime(existing.lockedOutUntil)] as const]
                                            : []),
                                        ...(existing.passkeyCount > 0 ? [[t`Ключі доступу`, String(existing.passkeyCount)] as const] : []),
                                        ...(existing.secondFactorFailures > 0
                                            ? [[t`Неправильних кодів поспіль`, String(existing.secondFactorFailures)] as const]
                                            : []),
                                        ...(existing.newDevicesLockedUntil
                                            ? [
                                                  [
                                                      t`Вхід з нових пристроїв заблоковано до`,
                                                      formatDateTime(existing.newDevicesLockedUntil),
                                                  ] as const,
                                              ]
                                            : []),
                                        ...(existing.activationPausedUntil
                                            ? [[t`Активацію призупинено до`, formatDateTime(existing.activationPausedUntil)] as const]
                                            : []),
                                        ...(existing.longActivationCodes
                                            ? [[t`Активація`, t`Лише довгі коди: забагато неправильних спроб`] as const]
                                            : []),
                                    ]}
                                />
                                {canSecurity && existing.canManageSecurity && <UserSignInLinks userId={existing.id} />}
                            </Card>
                        )}
                    </div>
                </form>
                {existing && canManage && !isOwn && existing.isActive && <AbsencesCard memberId={existing.id} own={false} />}
                {existing && hasTaxNumberCard(existing) && <TaxNumberCard user={existing} />}
            </div>
        </>
    );
}

/**
 * The personal data of an account for whoever may only read it: the phone and the address can be used at once.
 * @param props The props.
 * @param props.user The account.
 * @returns The list.
 */
function PersonalData({ user }: { readonly user: UserDetailsDto }) {
    const { t } = useLingui();
    return (
        <DescriptionList
            items={[
                [t`Прізвище`, user.lastName],
                [t`Ім'я`, user.firstName],
                [t`По батькові`, user.middleName],
                [
                    t`Телефон`,
                    user.phoneNumber && (
                        <a className={layout.link} href={`tel:${user.phoneNumber.replaceAll(/[^+\d]/g, "")}`}>
                            {user.phoneNumber}
                        </a>
                    ),
                ],
                [
                    t`Електронна пошта`,
                    <a className={layout.link} href={`mailto:${user.email}`}>
                        {user.email}
                    </a>,
                ],
                [t`РНОКПП`, user.taxNumber ?? (user.hasTaxNumber ? t`Внесено, приховано` : t`Не внесено`)],
            ]}
        />
    );
}

/**
 * Whether wrong passwords or codes limit the account's sign-in or activation now.
 * @param user The account.
 * @returns True when a lock, a lock of new devices, an activation pause or the activation ceiling holds.
 */
function hasSignInLimits(user: UserDetailsDto): boolean {
    return (
        user.lockedOutUntil !== null ||
        user.newDevicesLockedUntil !== null ||
        user.activationPausedUntil !== null ||
        user.longActivationCodes
    );
}
