import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import type {
    DocumentFieldDefinitionDto,
    DocumentFieldDefinitionInputDto,
    DocumentFieldKind,
    DocumentFieldMeaning,
} from "@/shared/api/schema";
import { meaningsOfKind } from "./capture";
import { longestText } from "@/shared/documents/documentFields";

/** The built-in type a new document starts with: «Службова записка» (matches BuiltInDocumentTypes.Memo). */
export const memoTypeId = "d0c70000-0000-7000-8000-000000000003";

/** The most own fields of a type (matches DocumentFields.MaxFields). */
export const maxFields = 20;

/** The longest name of a field and the longest option (match DocumentFields). */
export const maxLabelLength = 100;

/** The most options of a choice (matches DocumentFields.MaxOptions). */
export const maxOptions = 50;

/** The longest key of a field (matches DocumentFields.KeyMaxLength). */
const maxKeyLength = 32;

/** The longest number template (matches NumberTemplates.MaxLength). */
export const maxTemplateLength = 64;

/** The template of the built-in types (matches NumberTemplates.Default). */
export const defaultTemplate = "{yyyy}/{n}";

/** The longest registration number, and the digits its counter may take in time (match the server's). */
const maxNumberLength = 32;
const longestCounter = 7;

/** The marks of a template, each with what stands in its place. */
export const templateTokens = [
    { token: "{n}", meaning: msg`порядковий номер (обов'язково)` },
    { token: "{yyyy}", meaning: msg`рік чотирма цифрами` },
    { token: "{yy}", meaning: msg`рік двома цифрами` },
    { token: "{mm}", meaning: msg`місяць` },
    { token: "{code}", meaning: msg`код виду документа` },
    { token: "{unit}", meaning: msg`код підрозділу` },
] as const;

/**
 * What a number is made for.
 */
export interface NumberExample {
    /** The code of the type. */
    readonly code: string;
    /** The code of the unit. */
    readonly unit: string;
    /** The Kyiv day (`yyyy-MM-dd`). */
    readonly day: string;
}

/**
 * The number a template makes, with a counter of the given digits.
 * @param template The template.
 * @param example What the number is made for.
 * @param counter The digits of the counter.
 * @returns The number.
 */
export function numberOf(template: string, example: NumberExample, counter = "000001"): string {
    const year = example.day.slice(0, 4);
    const values: Readonly<Record<string, string>> = {
        "{n}": counter,
        "{yyyy}": year,
        "{yy}": year.slice(2),
        "{mm}": example.day.slice(5, 7),
        "{code}": example.code,
        "{unit}": example.unit,
    };
    return template.replace(/\{[a-z]+\}/gu, (token) => values[token] ?? token);
}

/**
 * What is wrong with a number template (the server checks the same, with the longest unit code of the organization).
 * @param template The template, "" for the default one.
 * @param hasOwnNumbers Whether the type counts on its own, from one again every year.
 * @param example What a number is made for.
 * @returns The message, or null.
 */
export function templateProblem(template: string, hasOwnNumbers: boolean, example: NumberExample): MessageDescriptor | null {
    const text = template.trim() || defaultTemplate;
    const counter = "{n}";
    const year = "{yyyy}";
    const shortYear = "{yy}";
    if (/[{}]/u.test(templateTokens.reduce((rest, { token }) => rest.replaceAll(token, ""), text))) {
        return msg`У шаблоні є невідома позначка. Використовуйте лише позначки з переліку.`;
    }

    if (text.split(counter).length !== 2) {
        return msg`Шаблон має містити позначку ${counter} рівно один раз.`;
    }

    if (hasOwnNumbers && !text.includes(year) && !text.includes(shortYear)) {
        return msg`Власна нумерація щороку починається з одиниці, тому додайте рік: ${year} або ${shortYear}.`;
    }

    return numberOf(text, example, "0".repeat(longestCounter)).length > maxNumberLength
        ? msg`Номер за цим шаблоном буде довшим за ${maxNumberLength} символів. Скоротіть шаблон.`
        : null;
}

/**
 * A field as the form of a type holds it.
 */
export interface FieldDraft {
    /** Tells the rows apart while they move; never sent. */
    readonly id: string;
    /** The key the values are kept by; null for a field not saved yet, which gets one from its name. */
    readonly key: string | null;
    readonly label: string;
    readonly kind: DocumentFieldKind;
    readonly isRequired: boolean;
    /** The longest value, as typed; "" for the longest of the kind. */
    readonly maxLength: string;
    /** The options, one per line. */
    readonly options: string;
    /** What the field means to the reading of a file, if anything; one the kind does not allow is not sent. */
    readonly meaning: DocumentFieldMeaning | null;
}

/**
 * The fields of a type as its form holds them.
 * @param fields The fields.
 * @returns The drafts in the same order.
 */
export function draftsOf(fields: readonly DocumentFieldDefinitionDto[]): FieldDraft[] {
    return fields.map((field) => ({
        id: field.key,
        key: field.key,
        label: field.label,
        kind: field.kind,
        isRequired: field.isRequired,
        maxLength: field.maxLength?.toString() ?? "",
        options: field.options.join("\n"),
        meaning: field.meaning,
    }));
}

/**
 * The options of a choice.
 * @param text The options, one per line.
 * @returns The options without empty lines.
 */
export function optionsOf(text: string): string[] {
    return text
        .split(/\r?\n/u)
        .map((option) => option.trim())
        .filter((option) => option !== "");
}

/**
 * Moves a field to a neighbouring place.
 * @param fields The fields.
 * @param index Its place.
 * @param offset -1 or 1.
 * @returns The fields in the new order (the same list when there is no such place).
 */
export function moveField(fields: readonly FieldDraft[], index: number, offset: -1 | 1): readonly FieldDraft[] {
    const field = fields[index];
    const neighbour = fields[index + offset];
    if (!field || !neighbour) {
        return fields;
    }

    return fields.map((item, place) => (place === index ? neighbour : place === index + offset ? field : item));
}

/**
 * What is wrong with a field, by its part.
 */
export interface FieldDraftProblems {
    readonly label?: MessageDescriptor;
    readonly maxLength?: MessageDescriptor;
    readonly options?: MessageDescriptor;
    readonly meaning?: MessageDescriptor;
}

/**
 * The meaning of a field its kind allows.
 * @param field The field.
 * @returns The meaning, or null.
 */
export function meaningOf({ kind, meaning }: Pick<FieldDraft, "kind" | "meaning">): DocumentFieldMeaning | null {
    return meaning !== null && meaningsOfKind[kind]?.includes(meaning) ? meaning : null;
}

/**
 * Checks a field of a type (the server checks the same).
 * @param field The field.
 * @param fields All the fields.
 * @returns What is wrong, by the part; empty when nothing is.
 */
export function problemsOf(field: FieldDraft, fields: readonly FieldDraft[]): FieldDraftProblems {
    const label = comparable(field.label);
    const most = longestText[field.kind];
    const options = optionsOf(field.options);
    const meaning = meaningOf(field);
    return {
        ...(label === "" && { label: msg`Вкажіть назву поля.` }),
        ...(label !== "" &&
            fields.some((other) => other.id !== field.id && comparable(other.label) === label) && {
                label: msg`Поле з такою назвою вже є.`,
            }),
        ...(most !== undefined && !fitsLength(field.maxLength, most) && { maxLength: msg`Вкажіть ціле число від 1 до ${most}.` }),
        ...(field.kind === "Choice" && optionsProblem(options)),
        ...(meaning !== null &&
            fields.some((other) => other.id !== field.id && meaningOf(other) === meaning) && {
                meaning: msg`Інше поле цього виду вже має таке значення.`,
            }),
    };
}

/**
 * Checks the options of a choice.
 * @param options The options.
 * @returns What is wrong; empty when nothing is.
 */
function optionsProblem(options: readonly string[]): FieldDraftProblems {
    if (options.length === 0) {
        return { options: msg`Додайте хоча б один варіант.` };
    }

    if (options.length > maxOptions) {
        return { options: msg`Варіантів може бути не більше ${maxOptions}.` };
    }

    if (options.some((option) => option.length > maxLabelLength)) {
        return { options: msg`Варіант не може бути довшим за ${maxLabelLength} символів.` };
    }

    return new Set(options.map(comparable)).size < options.length ? { options: msg`Варіанти повторюються.` } : {};
}

/**
 * Whether a longest value was given right.
 * @param text What was typed; "" for none.
 * @param most The most the kind allows.
 * @returns The answer.
 */
function fitsLength(text: string, most: number): boolean {
    const length = Number(text);
    return text.trim() === "" || (Number.isInteger(length) && length >= 1 && length <= most);
}

/**
 * Makes a name comparable: the case and the spaces around it make no difference.
 * @param text The name.
 * @returns The comparable name.
 */
function comparable(text: string): string {
    return text.trim().toLocaleLowerCase("uk");
}

/** The Ukrainian letters in Latin ones (the resolution № 55 of 2010, one form per letter). */
const latin: Readonly<Record<string, string>> = {
    а: "a",
    б: "b",
    в: "v",
    г: "h",
    ґ: "g",
    д: "d",
    е: "e",
    є: "ie",
    ж: "zh",
    з: "z",
    и: "y",
    і: "i",
    ї: "i",
    й: "i",
    к: "k",
    л: "l",
    м: "m",
    н: "n",
    о: "o",
    п: "p",
    р: "r",
    с: "s",
    т: "t",
    у: "u",
    ф: "f",
    х: "kh",
    ц: "ts",
    ч: "ch",
    ш: "sh",
    щ: "shch",
    ь: "",
    ю: "iu",
    я: "ia",
    "'": "",
    "’": "",
};

/**
 * A key for a new field: its name in Latin letters, unlike the keys already taken.
 * @param label The name.
 * @param taken The keys of the other fields.
 * @returns The key.
 */
export function keyOf(label: string, taken: ReadonlySet<string>): string {
    const written = [...label.trim().toLocaleLowerCase("uk")]
        .map((letter) => latin[letter] ?? letter)
        .join("")
        .replace(/[^a-z0-9]+/gu, "_")
        .replace(/^[_0-9]+/u, "")
        .slice(0, maxKeyLength - 3)
        .replace(/_+$/u, "");
    const base = written || "field";
    for (let number = 1; ; number++) {
        const key = number === 1 ? base : `${base}_${number}`;
        if (!taken.has(key)) {
            return key;
        }
    }
}

/**
 * The fields as the server takes them; a new one gets its key here and keeps it from then on.
 * @param drafts The fields of the form.
 * @returns The definitions in the same order.
 */
export function definitionsOf(drafts: readonly FieldDraft[]): DocumentFieldDefinitionInputDto[] {
    const taken = new Set(drafts.flatMap(({ key }) => (key === null ? [] : [key])));
    return drafts.map((draft) => {
        const key = draft.key ?? keyOf(draft.label, taken);
        taken.add(key);
        return {
            key,
            label: draft.label.trim(),
            kind: draft.kind,
            isRequired: draft.isRequired,
            maxLength: longestText[draft.kind] !== undefined && draft.maxLength.trim() !== "" ? Number(draft.maxLength) : null,
            options: draft.kind === "Choice" ? optionsOf(draft.options) : [],
            meaning: meaningOf(draft),
        };
    });
}
