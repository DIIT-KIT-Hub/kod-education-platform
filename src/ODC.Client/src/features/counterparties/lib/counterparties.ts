import { msg } from "@lingui/core/macro";
import type { MessageDescriptor } from "@lingui/core";
import type { CounterpartyContactDto, CounterpartyContactInputDto, CounterpartyKind } from "@/shared/api/schema";
import { isFullEmailAddress } from "@/shared/lib/emailAddress";
import { hasTaxNumberCheckDigit } from "@/shared/lib/taxNumber";

/** The most contacts of a counterparty (matches `Counterparty.MaxContacts`). */
export const maxContacts = 20;

/** The kinds in the order of the lists. */
export const counterpartyKinds: readonly CounterpartyKind[] = ["LegalEntity", "Entrepreneur", "Individual"];

/** The weights of the first seven digits of a code of the state register (ЄДРПОУ). */
const weights = [1, 2, 3, 4, 5, 6, 7];

/** The weights of the codes from 30000000 to 60000000. */
const middleWeights = [7, 1, 2, 3, 4, 5, 6];

/**
 * The weighted sum of the first seven digits modulo 11.
 * @param value Eight digits.
 * @param chosen The weights.
 * @param added What is added to every weight.
 * @returns The remainder, 0 to 10.
 */
function remainderOf(value: string, chosen: readonly number[], added: number): number {
    return chosen.reduce((sum, weight, index) => sum + (weight + added) * Number(value[index]), 0) % 11;
}

/**
 * Tells whether eight digits end with the check digit of a code of the state register (ЄДРПОУ). The server checks the same.
 * @param value The digits.
 * @returns Whether it is a code.
 */
export function isEdrpou(value: string): boolean {
    if (!/^\d{8}$/.test(value)) {
        return false;
    }

    const number = Number(value);
    const chosen = number >= 30_000_000 && number <= 60_000_000 ? middleWeights : weights;
    const first = remainderOf(value, chosen, 0);
    return (first < 10 ? first : remainderOf(value, chosen, 2) % 10) === Number(value[7]);
}

/**
 * What is wrong with a typed code.
 * @param kind Who the counterparty is: a legal entity has ЄДРПОУ, the others a taxpayer number, which a person may lack.
 * @param typed The code.
 * @returns The problem, or null.
 */
export function codeProblem(kind: CounterpartyKind, typed: string): MessageDescriptor | null {
    const code = typed.trim();
    if (kind === "LegalEntity") {
        if (code === "") {
            return msg`Вкажіть код ЄДРПОУ.`;
        }

        if (!/^\d{8}$/.test(code)) {
            return msg`Код ЄДРПОУ має складатися з 8 цифр.`;
        }

        return isEdrpou(code) ? null : msg`Неправильний код ЄДРПОУ: контрольна цифра не збігається.`;
    }

    if (code === "") {
        return kind === "Entrepreneur" ? msg`Вкажіть РНОКПП підприємця.` : null;
    }

    return hasTaxNumberCheckDigit(code) ? null : msg`РНОКПП — це 10 цифр. Перевірте, чи всі цифри правильні.`;
}

/**
 * A contact while it is being edited.
 */
export interface ContactDraft {
    /** Tells the contacts of the form apart. */
    readonly id: string;
    /** The full name. */
    readonly fullName: string;
    /** The position. */
    readonly position: string;
    /** The e-mail address. */
    readonly email: string;
    /** The phone. */
    readonly phone: string;
    /** The note. */
    readonly note: string;
}

/**
 * What is wrong with a contact, by the part.
 */
export type ContactProblems = Partial<Record<"fullName" | "email", MessageDescriptor>>;

/**
 * A new, empty contact.
 * @returns The contact.
 */
export function emptyContact(): ContactDraft {
    return { id: crypto.randomUUID(), fullName: "", position: "", email: "", phone: "", note: "" };
}

/**
 * The contacts of a counterparty as the form edits them.
 * @param contacts The contacts.
 * @returns The drafts.
 */
export function contactDraftsOf(contacts: readonly CounterpartyContactDto[]): readonly ContactDraft[] {
    return contacts.map((contact) => ({
        id: contact.id,
        fullName: contact.fullName,
        position: contact.position ?? "",
        email: contact.email ?? "",
        phone: contact.phone ?? "",
        note: contact.note ?? "",
    }));
}

/**
 * The contacts as the API takes them.
 * @param drafts The drafts.
 * @returns The contacts.
 */
export function contactsOf(drafts: readonly ContactDraft[]): CounterpartyContactInputDto[] {
    return drafts.map((draft) => ({
        fullName: draft.fullName.trim(),
        position: draft.position.trim() || null,
        email: draft.email.trim() || null,
        phone: draft.phone.trim() || null,
        note: draft.note.trim() || null,
    }));
}

/**
 * What is wrong with a contact.
 * @param draft The contact.
 * @returns The problems, none when it may be saved.
 */
export function contactProblems(draft: ContactDraft): ContactProblems {
    const email = draft.email.trim();
    return {
        ...(draft.fullName.trim() === "" && { fullName: msg`Вкажіть ім'я контактної особи.` }),
        ...(email !== "" && !isFullEmailAddress(email) && { email: msg`Вкажіть правильну електронну пошту.` }),
    };
}
