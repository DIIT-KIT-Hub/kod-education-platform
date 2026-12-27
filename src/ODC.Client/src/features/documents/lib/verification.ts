import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import type { SigningTimeSource, VerifiedDocumentState } from "@/shared/api/schema";

/**
 * Where the signing time kept with a signature came from.
 */
export const timeSourceNames: Record<SigningTimeSource, MessageDescriptor> = {
    TimeStamp: msg`Кваліфікована позначка часу в підписі, перевірена сервером`,
    SignatureAttribute: msg`Час, який записав у підпис комп'ютер підписанта. Позначки часу в підписі немає`,
    Receipt: msg`Час, коли сервер отримав підпис. Позначки часу в підписі немає`,
    Unknown: msg`Джерело часу не збережено`,
};

/**
 * How the public page speaks of the state of a document.
 */
export interface StateText {
    /** Whether the document is in force, still on its way or not in force. */
    readonly standing: "valid" | "pending" | "invalid";
    /** The state in a few words. */
    readonly title: MessageDescriptor;
    /** What it means. */
    readonly text: MessageDescriptor;
}

/**
 * The states of a document on the public page.
 */
export const stateTexts: Record<VerifiedDocumentState, StateText> = {
    Signed: {
        standing: "valid",
        title: msg`Документ чинний: його підписали всі`,
        text: msg`Усі підписи, передбачені маршрутом документа, зібрано.`,
    },
    Approved: {
        standing: "valid",
        title: msg`Документ погоджено`,
        text: msg`Усі рішення, передбачені маршрутом документа, отримано.`,
    },
    Archived: {
        standing: "valid",
        title: msg`Документ чинний і зберігається в архіві`,
        text: msg`Маршрут документа було завершено, перш ніж його перемістили в архів.`,
    },
    InSigning: {
        standing: "pending",
        title: msg`Документ ще підписують`,
        text: msg`Зібрано не всі підписи, передбачені маршрутом документа.`,
    },
    SentAgain: {
        standing: "pending",
        title: msg`Документ змінили та надіслали на підпис знову`,
        text: msg`Попередні підписи анульовано, нових зібрано ще не всі. Паперова копія може містити попередню версію.`,
    },
    NotInForce: {
        standing: "invalid",
        title: msg`Документ не чинний`,
        text: msg`Документ відхилено, або автор забрав його, щоб виправити.`,
    },
    Annulled: {
        standing: "invalid",
        title: msg`Документ анульовано за згодою сторін`,
        text: msg`Документ більше не чинний. Підписи, накладені на нього раніше, цього не змінюють.`,
    },
    ArchivedUnfinished: {
        standing: "invalid",
        title: msg`Документ не чинний: його перемістили в архів незавершеним`,
        text: msg`Зібрано не всі підписи, передбачені маршрутом документа.`,
    },
};

/**
 * What the public page says of a document signed elsewhere: the organization keeps it, and the verdicts beside the signatures
 * tell how much of them the cabinet could confirm. It never calls such a document one that everybody signed.
 */
export const importedStateText: StateText = {
    standing: "pending",
    title: msg`Документ підписали поза кабінетом`,
    text: msg`Організація імпортувала його й зберігає отриманий файл без змін. Що вдалося підтвердити про кожен підпис, зазначено нижче.`,
};

/**
 * What a level of a signature means, for a reader who does not know the formats.
 * @param level The level («B-LT», «XL-CSK», «BES»…).
 * @returns The meaning, or null for a level the cabinet does not know.
 */
export function levelMeaning(level: string | null | undefined): MessageDescriptor | null {
    switch (level) {
        case "BES":
        case "B-B":
            return msg`базовий`;
        case "T":
        case "B-T":
        case "C":
            return msg`з позначкою часу`;
        case "XL":
        case "XL-CSK":
        case "B-LT":
        case "B-LTA":
            return msg`з даними для тривалої перевірки`;
        case "E-A":
            return msg`CAdES з архівною позначкою часу`;
        default:
            return null;
    }
}

/**
 * Reads what a person entered to find a document: the code, or the whole address from a printed copy.
 * @param text The text.
 * @returns The code without the address around it.
 */
export function codeOf(text: string): string {
    const last =
        text
            .trim()
            .replace(/[?#].*$/u, "")
            .replace(/\/+$/u, "")
            .split("/")
            .at(-1) ?? "";
    return last.replace(/\s+/gu, "");
}
