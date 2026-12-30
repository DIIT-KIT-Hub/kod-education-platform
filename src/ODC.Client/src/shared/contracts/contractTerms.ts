import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import type {
    ContractField,
    ContractProlongation,
    ContractState,
    ContractTermsDto,
    ContractTermsRequestDto,
    UnitRefDto,
    UserLookupItemDto,
} from "@/shared/api/schema";
import { formatDay, formattingLocale } from "@/shared/i18n/format";

/** The currencies offered by name; another one is typed as its code. */
export const contractCurrencies = ["UAH", "USD", "EUR", "GBP", "PLN"] as const;

/** The limits of the terms (match ContractTerms on the server). */
export const contractLimits = { number: 100, subject: 500, notes: 2000, reason: 500, months: 120, noticeDays: 365 } as const;

/**
 * The names of the states of a contract.
 */
export const contractStateNames: Record<ContractState, MessageDescriptor> = {
    Draft: msg({ message: "Ще не укладено", context: "contract-state" }),
    Active: msg({ message: "Діє", context: "contract-state" }),
    Expiring: msg({ message: "Скоро закінчується", context: "contract-state" }),
    Expired: msg({ message: "Строк минув", context: "contract-state" }),
    Terminated: msg({ message: "Розірвано", context: "contract-state" }),
    Completed: msg({ message: "Виконано", context: "contract-state" }),
    Annulled: msg({ message: "Анульовано", context: "contract-state" }),
};

/**
 * What happens to a contract when its term ends.
 */
export const contractProlongationNames: Record<ContractProlongation, MessageDescriptor> = {
    None: msg({ message: "Не продовжується", context: "contract" }),
    Automatic: msg({ message: "Продовжується автоматично", context: "contract" }),
};

/**
 * The names of the terms in the record of their changes.
 */
export const contractFieldNames: Record<ContractField, MessageDescriptor> = {
    Number: msg({ message: "Номер договору", context: "contract" }),
    SignedOn: msg({ message: "Дата укладення", context: "contract" }),
    Subject: msg({ message: "Предмет договору", context: "contract" }),
    Amount: msg({ message: "Сума", context: "contract" }),
    Currency: msg({ message: "Валюта", context: "contract" }),
    Vat: msg({ message: "ПДВ", context: "contract" }),
    StartsOn: msg({ message: "Діє з", context: "contract" }),
    EndsOn: msg({ message: "Діє до", context: "contract" }),
    Prolongation: msg({ message: "Продовження", context: "contract" }),
    ProlongationMonths: msg({ message: "Період продовження, місяців", context: "contract" }),
    NoticeDays: msg({ message: "Повідомити про непродовження, днів", context: "contract" }),
    Responsible: msg({ message: "Відповідальна особа", context: "contract" }),
    Unit: msg({ message: "Відповідальний підрозділ", context: "contract" }),
    Notes: msg({ message: "Нотатки", context: "contract" }),
    DisagreementNote: msg({ message: "Нотатка про розбіжності", context: "contract" }),
};

/**
 * The terms of a contract while they are typed.
 */
export interface ContractForm {
    /** The number the parties gave it. */
    readonly number: string;
    /** The day it was made (`yyyy-MM-dd`, or an empty text). */
    readonly signedOn: string;
    /** What it is about. */
    readonly subject: string;
    /** The amount as typed. */
    readonly amount: string;
    /** The code of the currency. */
    readonly currency: string;
    /** Whether the amount includes VAT. */
    readonly includesVat: boolean;
    /** The first day. */
    readonly startsOn: string;
    /** The last day; an empty text for a contract without an end. */
    readonly endsOn: string;
    /** Whether it prolongs itself. */
    readonly automatic: boolean;
    /** By how many months, as typed. */
    readonly months: string;
    /** How many days before the end one may still refuse, as typed. */
    readonly noticeDays: string;
    /** Who keeps it. */
    readonly responsible: UserLookupItemDto | null;
    /** The unit that keeps it. */
    readonly unit: UnitRefDto | null;
    /** The notes of those who keep it. */
    readonly notes: string;
}

/**
 * What is wrong with the terms, by field.
 */
export type ContractProblems = Partial<Record<keyof ContractForm, MessageDescriptor>>;

/**
 * The form of a card.
 * @param terms The saved terms, or null when there are none.
 * @returns The form.
 */
export function contractFormOf(terms: ContractTermsDto | null | undefined): ContractForm {
    return {
        number: terms?.number ?? "",
        signedOn: terms?.signedOn ?? "",
        subject: terms?.subject ?? "",
        amount: terms?.amount == null ? "" : String(terms.amount).replace(".", ","),
        currency: terms?.currency ?? "UAH",
        includesVat: terms?.includesVat ?? false,
        startsOn: terms?.startsOn ?? "",
        endsOn: terms?.endsOn ?? "",
        automatic: terms?.prolongation === "Automatic",
        months: String(terms?.prolongationMonths ?? 12),
        noticeDays: String(terms?.noticeDays ?? 30),
        responsible: terms?.responsible ? { ...terms.responsible, email: "", position: null } : null,
        unit: terms?.unit ?? null,
        notes: terms?.notes ?? "",
    };
}

/**
 * Reads a typed amount: spaces between the digits and a comma or a point before the hundredths.
 * @param text The text.
 * @returns The amount; null for an empty text, undefined for one that is no amount.
 */
export function parseAmount(text: string): number | null | undefined {
    const value = text.replace(/\s/gu, "").replace(",", ".");
    if (value === "") {
        return null;
    }

    return /^\d{1,13}(\.\d{1,2})?$/u.test(value) ? Number(value) : undefined;
}

/**
 * Whether a typed text is a whole number from 1 to a limit.
 * @param text The text.
 * @param max The limit.
 * @returns True when it is.
 */
function isCount(text: string, max: number): boolean {
    return /^\d{1,3}$/u.test(text.trim()) && Number(text) >= 1 && Number(text) <= max;
}

/**
 * Finds what is wrong with the terms (the server checks the same).
 * @param form The form.
 * @returns The problems; empty when there are none.
 */
export function contractProblems(form: ContractForm): ContractProblems {
    const problems: { -readonly [Key in keyof ContractProblems]: ContractProblems[Key] } = {};
    if (!form.subject.trim()) {
        problems.subject = msg`Вкажіть предмет договору.`;
    }

    if (parseAmount(form.amount) === undefined) {
        problems.amount = msg`Вкажіть суму числом, наприклад 12 500,50.`;
    }

    if (form.amount.trim() && !/^[A-Za-z]{3}$/u.test(form.currency.trim())) {
        problems.currency = msg`Вкажіть код валюти з трьох латинських літер, наприклад CHF.`;
    }

    if (form.startsOn && form.endsOn && form.endsOn < form.startsOn) {
        problems.endsOn = msg`Договір не може закінчитися раніше, ніж починає діяти.`;
    }

    if (form.automatic) {
        if (!form.endsOn) {
            problems.endsOn = msg`Вкажіть останній день: від нього договір продовжується.`;
        }

        if (!isCount(form.months, contractLimits.months)) {
            problems.months = msg`Вкажіть від 1 до 120 місяців.`;
        }

        if (!isCount(form.noticeDays, contractLimits.noticeDays)) {
            problems.noticeDays = msg`Вкажіть від 1 до 365 днів.`;
        }
    }

    return problems;
}

/**
 * The request that saves the terms.
 * @param form The form, without problems.
 * @param shownChangedAt When the card the person saw was changed; null when it had no terms.
 * @param basisId The supplementary agreement the change comes from, or null.
 * @returns The request.
 */
export function contractRequest(form: ContractForm, shownChangedAt: string | null, basisId: string | null): ContractTermsRequestDto {
    const amount = parseAmount(form.amount) ?? null;
    return {
        subject: form.subject.trim(),
        prolongation: form.automatic ? "Automatic" : "None",
        number: form.number.trim() || null,
        signedOn: form.signedOn || null,
        amount,
        currency: amount === null ? null : form.currency.trim().toUpperCase(),
        includesVat: amount !== null && form.includesVat,
        startsOn: form.startsOn || null,
        endsOn: form.endsOn || null,
        prolongationMonths: form.automatic ? Number(form.months) : null,
        noticeDays: form.automatic ? Number(form.noticeDays) : null,
        responsibleId: form.responsible?.id ?? null,
        unitId: form.unit?.id ?? null,
        notes: form.notes.trim() || null,
        shownChangedAt,
        basisId,
    };
}

/**
 * Formats an amount with its currency («1 000,50 грн», «€7.00»).
 * @param amount The amount.
 * @param currency The code of the currency.
 * @returns The text.
 */
export function formatMoney(amount: number, currency: string | null | undefined): string {
    return currency
        ? new Intl.NumberFormat(formattingLocale(), { style: "currency", currency }).format(amount)
        : new Intl.NumberFormat(formattingLocale(), { minimumFractionDigits: 2 }).format(amount);
}

/**
 * A value of a changed term as people read it.
 * @param field The term.
 * @param value The recorded value.
 * @param translate Translates a name.
 * @returns The text.
 */
export function contractValue(field: ContractField, value: string | null, translate: (name: MessageDescriptor) => string): string {
    if (value === null) {
        return field === "EndsOn" ? translate(msg({ message: "безстроково", context: "contract" })) : "—";
    }

    switch (field) {
        case "SignedOn":
        case "StartsOn":
        case "EndsOn":
            return formatDay(value);
        case "Amount":
            return formatMoney(Number(value), null);
        case "Vat":
            return translate(
                value === "true" ? msg({ message: "з ПДВ", context: "contract" }) : msg({ message: "без ПДВ", context: "contract" }),
            );
        case "Prolongation":
            return translate(value === "Automatic" ? contractProlongationNames.Automatic : contractProlongationNames.None);
        default:
            return value;
    }
}
