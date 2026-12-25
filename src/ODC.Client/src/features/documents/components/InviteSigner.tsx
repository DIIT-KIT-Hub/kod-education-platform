import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { MailPlus } from "lucide-react";
import { useState } from "react";
import { createPortal } from "react-dom";
import { useForm } from "react-hook-form";
import { z } from "zod";
import { signingPageInfoQuery } from "@/shared/api/signingPageInfo";
import { isEdrpou } from "@/shared/lib/edrpou";
import { isFullEmailAddress } from "@/shared/lib/emailAddress";
import { hasTaxNumberCheckDigit } from "@/shared/lib/taxNumber";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { TextInput } from "@/shared/ui/TextInput";
import { invitedMember, maxInvited, type RouteMember } from "@/features/documents/lib/route";

/** The longest name (matches Invitee.NameMaxLength). */
const maxNameLength = 300;

/** The longest address the server keeps. */
const maxEmailLength = 256;

/**
 * Props of {@link InviteSigner}.
 */
export interface InviteSignerProps {
    /** Everybody on the route already. */
    readonly people: readonly RouteMember[];
    /** Adds the invited person to the chosen stage. */
    readonly onAdd: (member: RouteMember) => void;
}

/**
 * The button that puts a person without an account on the route, with its dialog.
 * @param props The props.
 * @returns The button, or why there is none any more.
 */
export function InviteSigner({ people, onAdd }: InviteSignerProps) {
    const { t } = useLingui();
    const [open, setOpen] = useState(false);
    const invited = people.filter((member) => member.invitee);
    if (invited.length >= maxInvited) {
        return (
            <p
                className={[layout.textSm, layout.muted].join(" ")}
            >{t`Без облікового запису документ можуть підписати не більше ${maxInvited} людей.`}</p>
        );
    }

    return (
        <div className={layout.row}>
            <Button variant="ghost" size="sm" icon={MailPlus} onClick={() => setOpen(true)}>
                {t`Запросити зовнішнього підписанта`}
            </Button>
            {/* The route stands inside the form of the document, and a form must not stand inside another. */}
            {createPortal(
                <Dialog
                    open={open}
                    onClose={() => setOpen(false)}
                    title={t`Запросити зовнішнього підписанта`}
                    description={t`Для людини без облікового запису. Коли настане її черга, кабінет надішле на електронну пошту посилання з кодом. Документ вона побачить лише після того, як підтвердить особу своїм ключем.`}
                >
                    {open && (
                        <InviteForm
                            taken={invited.map((member) => member.person.email.toLowerCase())}
                            onClose={() => setOpen(false)}
                            onAdd={(member) => {
                                setOpen(false);
                                onAdd(member);
                            }}
                        />
                    )}
                </Dialog>,
                document.body,
            )}
        </div>
    );
}

/**
 * Props of {@link InviteForm}.
 */
interface InviteFormProps {
    /** The addresses invited already. */
    readonly taken: readonly string[];
    /** Closes the dialog. */
    readonly onClose: () => void;
    /** Adds the person. */
    readonly onAdd: (member: RouteMember) => void;
}

/**
 * Asks who is invited: the name, the address and by what their key is recognized.
 * @param props The props.
 * @returns The form.
 */
function InviteForm({ taken, onClose, onAdd }: InviteFormProps) {
    const { t } = useLingui();
    const info = useQuery(signingPageInfoQuery);
    const schema = z
        .object({
            name: z
                .string()
                .trim()
                .min(1, t`Вкажіть прізвище, ім'я та по батькові.`)
                .max(maxNameLength, t`Ім'я не може бути довшим за ${maxNameLength} символів.`),
            email: z
                .string()
                .trim()
                .refine(isFullEmailAddress, t`Вкажіть адресу електронної пошти.`)
                .refine((email) => !taken.includes(email.toLowerCase()), t`Людину з цією адресою вже запрошено.`),
            taxNumber: z
                .string()
                .trim()
                .refine((code) => code === "" || hasTaxNumberCheckDigit(code), t`РНОКПП — це 10 цифр. Перевірте, чи всі цифри правильні.`),
            edrpou: z
                .string()
                .trim()
                .refine((code) => code === "" || isEdrpou(code), t`Код ЄДРПОУ — це 8 цифр. Перевірте, чи всі цифри правильні.`),
        })
        .refine((form) => form.taxNumber !== "" || form.edrpou !== "", {
            path: ["taxNumber"],
            message: t`Вкажіть РНОКПП або код ЄДРПОУ: за ними кабінет упізнає ключ цієї людини.`,
        });
    const { register, handleSubmit, formState } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { name: "", email: "", taxNumber: "", edrpou: "" },
    });
    const { errors } = formState;

    if (info.data && !info.data.externalSigning) {
        return (
            <div className={layout.stack}>
                <Alert tone="outline" title={t`Запрошення вимкнено`}>
                    {t`Адміністратор кабінету вимкнув підписання без облікового запису. Додайте до маршруту людину, яка має обліковий запис.`}
                </Alert>
                <DialogActions>
                    <Button variant="secondary" onClick={onClose}>
                        {t`Закрити`}
                    </Button>
                </DialogActions>
            </div>
        );
    }

    /**
     * Adds the person to the route.
     * @param form The form values.
     */
    function add({ name, email, taxNumber, edrpou }: z.infer<typeof schema>): void {
        onAdd(invitedMember({ name, email, taxNumber: taxNumber || null, edrpou: edrpou || null }));
    }

    return (
        <form
            className={layout.stack}
            noValidate
            onSubmit={(event) => {
                // React passes the event on to the form of the document, which must not be sent with it.
                event.stopPropagation();
                void handleSubmit(add)(event);
            }}
        >
            <Field label={t`Прізвище, ім'я та по батькові`} required error={errors.name?.message}>
                {(ids) => <TextInput {...ids} {...register("name")} maxLength={maxNameLength} autoComplete="off" />}
            </Field>
            <Field
                label={t`Електронна пошта`}
                required
                hint={t`Перевірте кожну літеру: сюди надійде код запрошення.`}
                error={errors.email?.message}
            >
                {(ids) => (
                    <TextInput
                        {...ids}
                        {...register("email")}
                        type="email"
                        inputMode="email"
                        maxLength={maxEmailLength}
                        autoComplete="off"
                    />
                )}
            </Field>
            <Field label={t`РНОКПП`} hint={t`Має збігатися з номером у сертифікаті ключа.`} error={errors.taxNumber?.message}>
                {(ids) => <TextInput {...ids} {...register("taxNumber")} inputMode="numeric" maxLength={10} autoComplete="off" />}
            </Field>
            <Field
                label={t`Код ЄДРПОУ організації`}
                hint={t`Заповніть, якщо людина підписує від імені організації. Без РНОКПП підписати зможе будь-хто з ключем цієї організації.`}
                error={errors.edrpou?.message}
            >
                {(ids) => <TextInput {...ids} {...register("edrpou")} inputMode="numeric" maxLength={8} autoComplete="off" />}
            </Field>
            <DialogActions>
                <Button variant="secondary" onClick={onClose}>
                    {t`Скасувати`}
                </Button>
                <Button type="submit" icon={MailPlus}>
                    {t`Додати до маршруту`}
                </Button>
            </DialogActions>
        </form>
    );
}
