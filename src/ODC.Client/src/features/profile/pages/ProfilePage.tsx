import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Briefcase, Camera, Check, Save, ShieldCheck } from "lucide-react";
import { useState } from "react";
import { useForm, useWatch } from "react-hook-form";
import { Link } from "react-router";
import { z } from "zod";
import { AbsencesCard } from "@/shared/absences/AbsencesCard";
import { ApiError, describeError } from "@/shared/api/problem";
import type { ProfileDto } from "@/shared/api/schema";
import { stepUpRequiredCode } from "@/shared/api/stepUp";
import { formatDateTime } from "@/shared/i18n/format";
import { localeNames, locales, type Locale } from "@/shared/i18n/i18n";
import { isFullEmailAddress } from "@/shared/lib/emailAddress";
import { isEmailCode, normalizeEmailCode } from "@/shared/lib/emailCode";
import { pageOf } from "@/shared/lib/pagedList";
import { setTheme, useTheme, type Theme } from "@/shared/lib/preferences";
import { hasTaxNumberCheckDigit } from "@/shared/lib/taxNumber";
import { changeLanguage } from "@/shared/session/language";
import { profileKeys, profileQuery } from "@/shared/session/profile";
import { hasPermission, Permissions, reloadAuthContext, useCurrentUser } from "@/shared/session/session";
import { TaxNumberBadge, taxNumberState } from "@/shared/signing/TaxNumberStatus";
import layout from "@/shared/styles/layout.module.css";
import { Avatar } from "@/shared/ui/Avatar";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { Disclosure } from "@/shared/ui/Disclosure";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Field } from "@/shared/ui/Field";
import { Icon } from "@/shared/ui/Icon";
import { List, ListItem } from "@/shared/ui/List";
import { PageHeader } from "@/shared/ui/PageHeader";
import { Pager } from "@/shared/ui/Pager";
import { Segmented, type SegmentedOption } from "@/shared/ui/Segmented";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { profileApi } from "@/features/profile/api/profileApi";
import { ColorsCard } from "@/features/profile/components/ColorsCard";
import { ProfileTabs } from "@/features/profile/components/ProfileTabs";
import styles from "./profile.module.css";

/**
 * The profile overview: the person's data, contacts, positions and permissions, and beside them how the cabinet looks for
 * them (the language, the theme and the colours).
 * @returns The page.
 */
export function ProfilePage() {
    const { t } = useLingui();
    const profile = useQuery(profileQuery);
    const user = useCurrentUser();

    return (
        <>
            <PageHeader title={t`Мій профіль`} subtitle={t`Особисті дані, посади та доступні можливості.`} />
            <ProfileTabs current="overview" />
            {profile.isPending && <SkeletonPage header={false} />}
            {profile.data && (
                <div className={layout.split}>
                    <div className={[layout.stackLg, layout.stagger].join(" ")}>
                        <Identity profile={profile.data} />
                        {!profile.data.emailConfirmed && <EmailConfirmation key={profile.data.email} profile={profile.data} />}
                        <Contacts profile={profile.data} />
                        <TaxNumber profile={profile.data} />
                        <Positions profile={profile.data} />
                        {profile.data.positions.length > 0 && <AbsencesCard memberId={user.id} own />}
                        <MyPermissions profile={profile.data} />
                    </div>
                    <div className={layout.stackLg}>
                        <Language />
                        <Appearance />
                        <ColorsCard />
                    </div>
                </div>
            )}
        </>
    );
}

/**
 * Props of the profile cards.
 */
interface ProfileCardProps {
    /** The profile. */
    readonly profile: ProfileDto;
}

/**
 * The photo, name, e-mail and sign-in state.
 * @param props The profile.
 * @returns The card.
 */
function Identity({ profile }: ProfileCardProps) {
    const { t } = useLingui();
    return (
        <Card>
            <div className={styles.identity}>
                <Link className={styles.photo} to="/account/photo" title={t`Змінити фото`}>
                    <Avatar name={profile.fullName} photoId={profile.photoId} size="lg" decorative />
                    <span className={styles.photoEdit} aria-hidden="true">
                        <Icon icon={Camera} size="sm" />
                    </span>
                    <span className={layout.visuallyHidden}>{t`Змінити фото`}</span>
                </Link>
                <div className={layout.stackSm}>
                    <h2 className={styles.name}>{profile.fullName}</h2>
                    <span className={layout.muted}>{profile.email}</span>
                    <div className={layout.cluster}>
                        {profile.twoFactorEnabled && (
                            <Badge tone="outline" icon={ShieldCheck}>
                                {t`Двофакторна автентифікація`}
                            </Badge>
                        )}
                        <span className={[layout.textSm, layout.muted].join(" ")}>
                            {t`Останній вхід: ${formatDateTime(profile.lastSignInAt)}`}
                        </span>
                    </div>
                </div>
            </div>
        </Card>
    );
}

/**
 * The positions of the user, linked to their units for whoever may open the structure.
 * @param props The profile.
 * @returns The card.
 */
function Positions({ profile }: ProfileCardProps) {
    const { t } = useLingui();
    const canOpen = hasPermission(useCurrentUser(), Permissions.structureView);
    const [page, setPage] = useState(1);
    const listed = pageOf(profile.positions, page, 10);
    return (
        <Card title={t`Посади`}>
            {profile.positions.length === 0 ? (
                <EmptyState
                    icon={Briefcase}
                    title={t`Посад не призначено`}
                    text={t`Посади призначає адміністратор Вашої організації або відділ кадрів.`}
                />
            ) : (
                <List>
                    {listed.items.map((position) => (
                        <ListItem
                            key={`${position.unitId}:${position.roleId}`}
                            to={canOpen ? `/structure/${position.unitId}` : undefined}
                            start={
                                <span className={styles.tile}>
                                    <Icon icon={Briefcase} />
                                </span>
                            }
                            title={position.title ?? position.roleName}
                            meta={`${position.unitName} · ${t`роль «${position.roleName}»`}`}
                            end={position.isPrimary && <Badge tone="outline">{t`Основна`}</Badge>}
                        />
                    ))}
                </List>
            )}
            <Pager page={listed.page} pageSize={listed.pageSize} totalCount={listed.totalCount} onPage={setPage} />
        </Card>
    );
}

/**
 * Every effective permission of the user, folded: the menu already shows the sections they open.
 * @param props The profile.
 * @returns The card.
 */
function MyPermissions({ profile }: ProfileCardProps) {
    const { t } = useLingui();
    const [page, setPage] = useState(1);
    const listed = pageOf(profile.permissions, page, 10);
    return (
        <Disclosure icon={ShieldCheck} title={t`Мої дозволи`} count={profile.permissions.length}>
            <List>
                {listed.items.map((permission) => (
                    <ListItem
                        key={permission.code}
                        start={<Icon icon={Check} size="sm" />}
                        title={permission.title || permission.code}
                        meta={permission.description}
                    />
                ))}
            </List>
            <Pager page={listed.page} pageSize={listed.pageSize} totalCount={listed.totalCount} onPage={setPage} />
        </Disclosure>
    );
}

/**
 * «РНОКПП»: the person's own taxpayer number, which every signature must carry, and whether a signature of the
 * cabinet's challenge bound it to this account (the signing window asks for that before the first signature). A
 * platform administrator, who has nobody above to ask, enters and changes their own here; everyone else sees it and is
 * told that an administrator enters it in the employee's card. A change unbinds the number until it is confirmed again.
 * @param props The profile.
 * @returns The card.
 */
function TaxNumber({ profile }: ProfileCardProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const schema = z.object({
        taxNumber: z
            .string()
            .trim()
            .regex(/^(\d{10})?$/, t`РНОКПП має складатися з 10 цифр.`)
            .refine(
                (value) => value === "" || !/^\d{10}$/.test(value) || hasTaxNumberCheckDigit(value),
                t`У РНОКПП помилка: контрольна цифра не збігається. Перевірте номер.`,
            ),
    });
    const { register, handleSubmit, formState, reset, setError } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { taxNumber: profile.taxNumber ?? "" },
    });

    /**
     * Saves the number (empty removes it).
     * @param values The form values.
     */
    async function save(values: z.infer<typeof schema>): Promise<void> {
        try {
            await profileApi.taxNumber(values.taxNumber || null);
            reset(values);
            await queryClient.invalidateQueries({ queryKey: profileKeys.all });
            toast(t`РНОКПП збережено`);
        } catch (failure) {
            if (failure instanceof ApiError && failure.code === "tax_number_taken") {
                setError(
                    "taxNumber",
                    { message: failure.detail || t`Цей РНОКПП уже вказано в іншому обліковому записі.` },
                    { shouldFocus: true },
                );
                return;
            }

            toast(describeError(failure, t`Не вдалося зберегти РНОКПП. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    return (
        <Card title={t`РНОКПП`} actions={<TaxNumberBadge state={taxNumberState(profile)} />}>
            {profile.canEditTaxNumber ? (
                <form className={layout.stack} noValidate onSubmit={handleSubmit(save)}>
                    <Field
                        label={t`Номер, 10 цифр`}
                        hint={t`Сервер звіряє цей номер із РНОКПП у сертифікаті Вашого ключа. Якщо змінити номер, його доведеться знову підтвердити підписом.`}
                        error={formState.errors.taxNumber?.message}
                    >
                        {(ids) => <TextInput {...ids} {...register("taxNumber")} inputMode="numeric" autoComplete="off" maxLength={10} />}
                    </Field>
                    <div>
                        <Button type="submit" variant="secondary" icon={Save} busy={formState.isSubmitting} disabled={!formState.isDirty}>
                            {t`Зберегти`}
                        </Button>
                    </div>
                </form>
            ) : (
                profile.taxNumber && <p className={styles.taxNumber}>{profile.taxNumber}</p>
            )}
            <p className={[layout.textSm, layout.muted].join(" ")}>
                {profile.canEditTaxNumber
                    ? t`Ви адміністратор усіх організацій, тож вносите свій РНОКПП самі.`
                    : t`РНОКПП у Вашу картку працівника вносить адміністратор.`}{" "}
                {profile.taxNumberConfirmed
                    ? t`Ви підтвердили цей номер підписом свого ключа.`
                    : t`Номер підтверджують один раз, під час першого підпису: Ви прочитаєте заяву кабінету й підпишете її своїм ключем.`}
            </p>
        </Card>
    );
}

/**
 * «Підтвердьте адресу»: shown while nobody proved the account's address (a new one, changed in the profile or by an
 * administrator; review R1-X01). Until then the cabinet's e-mails to it name nobody. The server e-mails a six-digit code
 * to the address and answers a token, which goes back with the code the owner typed; wrong codes count toward a limit of
 * their own (never the sign-in's). Asking again sends the token held, so the code of the previous e-mail still works
 * (review R1-Y03), and the code is sent without the spaces and dashes a pasted one may carry (review R6-Y05).
 * @param props The profile.
 * @returns The card.
 */
function EmailConfirmation({ profile }: ProfileCardProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [token, setToken] = useState<string | null>(null);
    const [sending, setSending] = useState(false);
    const schema = z.object({
        code: z.string().refine(isEmailCode, t`Введіть шість цифр із листа.`),
    });
    const { register, handleSubmit, formState, reset, setError } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { code: "" },
    });

    /**
     * Asks the server to e-mail a new code.
     */
    async function send(): Promise<void> {
        setSending(true);
        try {
            const sent = await profileApi.sendEmailCode(token);
            setToken(sent.token);
            reset({ code: "" });
            toast(t`Код надіслано на ${profile.email}`);
        } catch (failure) {
            if (failure instanceof ApiError && failure.code === "email_already_confirmed") {
                await queryClient.invalidateQueries({ queryKey: profileKeys.all });
                return;
            }

            toast(describeError(failure, t`Не вдалося надіслати код. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setSending(false);
        }
    }

    /**
     * Confirms the address with the typed code.
     * @param values The form values.
     */
    async function confirm(values: z.infer<typeof schema>): Promise<void> {
        if (token === null) {
            return;
        }

        try {
            await profileApi.confirmEmail(token, normalizeEmailCode(values.code));
            await queryClient.invalidateQueries({ queryKey: profileKeys.all });
            toast(t`Електронну пошту підтверджено`);
        } catch (failure) {
            if (failure instanceof ApiError && failure.code === "email_code_invalid") {
                setError("code", { message: failure.detail || t`Код неправильний.` }, { shouldFocus: true });
                return;
            }

            if (failure instanceof ApiError && failure.code === "email_confirmation_invalid") {
                setToken(null);
            }

            toast(describeError(failure, t`Не вдалося підтвердити адресу. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    return (
        <Card title={t`Підтвердьте адресу`} actions={<Badge tone="dashed">{t`Не підтверджено`}</Badge>}>
            <p className={[layout.textSm, layout.muted].join(" ")}>
                {t`Адресу ${profile.email} ще не підтверджено. Поки що листи кабінету надходять на неї без Вашого імені, а листи про звернення до підтримки не надходять зовсім.`}
            </p>
            {token !== null && (
                <form className={layout.stack} noValidate onSubmit={handleSubmit(confirm)}>
                    <Field
                        label={t`Код із листа`}
                        hint={t`Код діє 10 хвилин. Підійде й код із попереднього листа.`}
                        required
                        error={formState.errors.code?.message}
                    >
                        {(ids) => (
                            <TextInput {...ids} {...register("code")} inputMode="numeric" autoComplete="one-time-code" maxLength={16} />
                        )}
                    </Field>
                    <div>
                        <Button type="submit" variant="primary" icon={Check} busy={formState.isSubmitting}>
                            {t`Підтвердити`}
                        </Button>
                    </div>
                </form>
            )}
            <div>
                <Button type="button" variant="secondary" busy={sending} onClick={() => void send()}>
                    {token === null ? t`Надіслати код` : t`Надіслати код ще раз`}
                </Button>
            </div>
        </Card>
    );
}

/**
 * The name, the e-mail and the phone number. Everyone changes the phone; the name and the e-mail (the login) only users
 * who administer their whole account (a system administrator always), the others ask their administrator or HR. A new
 * e-mail needs the current authenticator code (it is the sign-in name), and the old address is told about the change.
 * @param props The profile.
 * @returns The card.
 */
function Contacts({ profile }: ProfileCardProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const editable = profile.canEditPersonalData;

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
        email: z
            .string()
            .trim()
            .min(1, t`Вкажіть електронну пошту.`)
            .max(256)
            .refine(isFullEmailAddress, t`Вкажіть повну адресу, наприклад name@example.com.`),
        phoneNumber: z
            .string()
            .trim()
            .max(32, t`Вкажіть номер телефону цифрами, наприклад +380 44 123 45 67.`)
            .refine(
                (value) => value === "" || /^\+?[\d\s().-]{5,}$/u.test(value),
                t`Вкажіть номер телефону цифрами, наприклад +380 44 123 45 67.`,
            ),
        authenticatorCode: z.string().trim().max(16),
    });

    const { register, handleSubmit, formState, reset, setError, control } = useForm({
        resolver: zodResolver(schema),
        defaultValues: {
            lastName: profile.lastName,
            firstName: profile.firstName,
            middleName: profile.middleName ?? "",
            email: profile.email,
            phoneNumber: profile.phoneNumber ?? "",
            authenticatorCode: "",
        },
    });
    const email = useWatch({ control, name: "email" });
    const emailChanged = editable && email.trim().toLowerCase() !== profile.email.toLowerCase();

    /**
     * Saves the changes; the name and the e-mail are sent only when the user may change them.
     * @param values The form values.
     */
    async function save(values: z.infer<typeof schema>): Promise<void> {
        const { authenticatorCode, ...contacts } = values;
        if (emailChanged && authenticatorCode === "") {
            setError("authenticatorCode", { message: t`Введіть код із застосунку-автентифікатора.` }, { shouldFocus: true });
            return;
        }

        try {
            await profileApi.update(
                editable
                    ? { ...contacts, phoneNumber: contacts.phoneNumber || null, authenticatorCode: emailChanged ? authenticatorCode : null }
                    : { lastName: null, firstName: null, middleName: null, email: null, phoneNumber: contacts.phoneNumber || null },
            );
            reset({ ...values, authenticatorCode: "" });
            await queryClient.invalidateQueries({ queryKey: profileKeys.all });
            if (editable) {
                // The shell shows the name from the auth context, re-issued with the new tokens.
                await reloadAuthContext(queryClient);
            }

            toast(t`Зміни збережено`);
        } catch (failure) {
            if (failure instanceof ApiError && failure.code === stepUpRequiredCode) {
                setError("authenticatorCode", { message: failure.detail }, { shouldFocus: true });
                return;
            }

            toast(describeError(failure, t`Не вдалося зберегти зміни. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    return (
        <Card title={editable ? t`Особисті дані` : t`Контакти`}>
            <form className={styles.contacts} noValidate onSubmit={handleSubmit(save)}>
                {editable && (
                    <>
                        <Field label={t`Прізвище`} required error={formState.errors.lastName?.message}>
                            {(ids) => <TextInput {...ids} {...register("lastName")} autoComplete="family-name" maxLength={64} />}
                        </Field>
                        <Field label={t`Ім'я`} required error={formState.errors.firstName?.message}>
                            {(ids) => <TextInput {...ids} {...register("firstName")} autoComplete="given-name" maxLength={64} />}
                        </Field>
                        <Field label={t`По батькові`}>
                            {(ids) => <TextInput {...ids} {...register("middleName")} autoComplete="additional-name" maxLength={64} />}
                        </Field>
                    </>
                )}
                <Field label={t`Електронна пошта (логін)`} required={editable} error={formState.errors.email?.message}>
                    {(ids) =>
                        editable ? (
                            <TextInput
                                {...ids}
                                {...register("email")}
                                type="email"
                                inputMode="email"
                                autoComplete="email"
                                maxLength={256}
                            />
                        ) : (
                            <TextInput {...ids} value={profile.email} disabled readOnly />
                        )
                    }
                </Field>
                {emailChanged && (
                    <Field
                        label={t`Код із застосунку-автентифікатора`}
                        hint={t`Нова адреса стане логіном: підтвердьте зміну кодом. На попередню адресу надійде повідомлення.`}
                        required
                        error={formState.errors.authenticatorCode?.message}
                    >
                        {(ids) => (
                            <TextInput
                                {...ids}
                                {...register("authenticatorCode")}
                                inputMode="numeric"
                                autoComplete="one-time-code"
                                maxLength={16}
                            />
                        )}
                    </Field>
                )}
                <Field label={t`Телефон`} error={formState.errors.phoneNumber?.message}>
                    {(ids) => (
                        <TextInput {...ids} {...register("phoneNumber")} type="tel" placeholder="+380…" autoComplete="tel" maxLength={32} />
                    )}
                </Field>
                <div>
                    <Button type="submit" variant="secondary" icon={Save} busy={formState.isSubmitting} disabled={!formState.isDirty}>
                        {t`Зберегти`}
                    </Button>
                </div>
            </form>
            <p className={[layout.textSm, layout.muted].join(" ")}>
                {editable
                    ? t`Змінити посади можна в розділі «Адміністрування», на сторінці «Користувачі».`
                    : t`ПІБ, електронну пошту та посади змінює адміністратор Вашої організації або відділ кадрів.`}
            </p>
        </Card>
    );
}

/**
 * The interface language: saved in the profile, so it follows the user to every device, and applied at once.
 * @returns The card.
 */
function Language() {
    const { i18n, t } = useLingui();
    const queryClient = useQueryClient();
    const [busy, setBusy] = useState(false);

    /**
     * Changes the language.
     * @param language The language code.
     */
    async function change(language: Locale): Promise<void> {
        setBusy(true);
        try {
            await changeLanguage(queryClient, language);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося змінити мову.`), { tone: "error" });
        } finally {
            setBusy(false);
        }
    }

    return (
        <Card title={t`Мова інтерфейсу`}>
            <fieldset className={styles.fieldset} disabled={busy}>
                <Segmented
                    label={t`Мова інтерфейсу`}
                    value={i18n.locale as Locale}
                    options={locales.map((locale) => ({
                        value: locale,
                        label: <span lang={locale}>{localeNames[locale]}</span>,
                        hint: locale.toUpperCase(),
                    }))}
                    onChange={(language) => void change(language)}
                />
            </fieldset>
            <p className={[layout.textSm, layout.muted].join(" ")}>
                {t`Мова зберігається у профілі й застосовується на всіх Ваших пристроях.`}
            </p>
        </Card>
    );
}

/**
 * The colour theme: remembered in this browser and applied at once (the system's one until the person chooses).
 * @returns The card.
 */
function Appearance() {
    const { t } = useLingui();
    const theme = useTheme();
    const options: readonly SegmentedOption<Theme>[] = [
        { value: "light", label: t`Світла` },
        { value: "dark", label: t`Темна` },
    ];

    return (
        <Card title={t`Тема оформлення`}>
            <Segmented label={t`Тема оформлення`} value={theme} options={options} onChange={setTheme} />
            <p className={[layout.textSm, layout.muted].join(" ")}>
                {t`Тема запам'ятовується в цьому браузері. Доки Ви її не оберете, вона така сама, як на Вашому пристрої.`}
            </p>
        </Card>
    );
}
