import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import type { TypeSignDto, TypeSignInputDto, TypeSignPlace } from "@/shared/api/schema";

/** The most signs of a type and the longest one (match the server). */
export const maxSigns = 20;
export const maxSignLength = 100;

/**
 * Where a sign is looked for.
 */
export const signPlaceNames: Record<TypeSignPlace, MessageDescriptor> = {
    Title: msg({ message: "У назві", context: "type-sign" }),
    Anywhere: msg({ message: "Будь-де", context: "type-sign" }),
};

/** What a sign says about the type, the strongest first; one below zero speaks against it. */
export const signWeights = [
    { weight: 3, name: msg({ message: "Сильно свідчить за цей вид", context: "type-sign" }) },
    { weight: 2, name: msg({ message: "Свідчить за цей вид", context: "type-sign" }) },
    { weight: 1, name: msg({ message: "Трохи свідчить за цей вид", context: "type-sign" }) },
    { weight: -1, name: msg({ message: "Трохи свідчить проти", context: "type-sign" }) },
    { weight: -2, name: msg({ message: "Свідчить проти", context: "type-sign" }) },
    { weight: -3, name: msg({ message: "Сильно свідчить проти", context: "type-sign" }) },
] as const;

/**
 * A sign as the form of a type holds it.
 */
export interface SignDraft extends TypeSignDto {
    /** Tells the rows apart; never sent. */
    readonly id: string;
}

/**
 * The signs as the form holds them.
 * @param signs The signs, or null for the built-in ones.
 * @returns The drafts, or null.
 */
export function signDraftsOf(signs: readonly TypeSignDto[] | null): readonly SignDraft[] | null {
    return signs?.map(({ text, place, weight }) => ({ id: crypto.randomUUID(), text, place, weight })) ?? null;
}

/**
 * An empty sign.
 * @returns The draft.
 */
export function newSign(): SignDraft {
    return { id: crypto.randomUUID(), text: "", place: "Title", weight: 2 };
}

/**
 * What is wrong with a sign (the server checks the same).
 * @param sign The sign.
 * @param signs All the signs.
 * @returns The message, or null.
 */
export function signProblem(sign: SignDraft, signs: readonly SignDraft[]): MessageDescriptor | null {
    const text = comparable(sign.text);
    if (text === "") {
        return msg`Вкажіть слова або приберіть ознаку.`;
    }

    return signs.some((other) => other.id !== sign.id && comparable(other.text) === text) ? msg`Така ознака вже є.` : null;
}

/**
 * Whether the signs may be saved.
 * @param signs The signs, or null for the built-in ones.
 * @returns The answer.
 */
export function signsAreRight(signs: readonly SignDraft[] | null): boolean {
    return signs === null || signs.every((sign) => signProblem(sign, signs) === null);
}

/**
 * The signs as the server takes them.
 * @param signs The signs, or null for the built-in ones.
 * @returns The request's part.
 */
export function signsToSend(signs: readonly SignDraft[] | null): TypeSignInputDto[] | null {
    return signs?.map(({ text, place, weight }) => ({ text: text.trim(), place, weight })) ?? null;
}

/**
 * Makes a text comparable.
 * @param text The text.
 * @returns It in lower case without the spaces around it.
 */
function comparable(text: string): string {
    return text.trim().toLocaleLowerCase("uk");
}
