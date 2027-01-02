import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import type { DocumentFieldDefinitionDto, DocumentFieldInputDto, DocumentFieldKind } from "@/shared/api/schema";

/** The longest value of each kind of text (matches DocumentFields.TextMaxLength and MultilineMaxLength). */
export const longestText: Partial<Record<DocumentFieldKind, number>> = { Text: 500, Multiline: 4000 };

/** The longest number, its sign and separator among the characters (matches DocumentFields.NumberMaxLength). */
export const longestNumber = 28;

/** A number as the server reads it: a sign, digits and one decimal comma or point. */
const numberPattern = /^[+-]?(?:\d+[.,]?\d*|[.,]\d+)$/u;

/**
 * Whether a text is a number the server accepts.
 * @param text The text without spaces around it.
 * @returns The answer.
 */
export function isNumberText(text: string): boolean {
    return text.length <= longestNumber && numberPattern.test(text);
}

/**
 * The values of a document's own fields by the keys of the fields, as the form holds them. Those of another type stay
 * here while the form is open, so a type chosen by mistake costs nothing.
 */
export type FieldValues = Readonly<Record<string, string>>;

/**
 * Whether a value fits a field: the type may have been changed since the document was saved.
 * @param field The field.
 * @param value The value.
 * @returns The answer.
 */
function fits(field: DocumentFieldDefinitionDto, value: string): boolean {
    switch (field.kind) {
        case "Choice":
            return field.options.includes(value);
        case "Date":
            return /^\d{4}-\d{2}-\d{2}$/u.test(value);
        case "Flag":
            return value === "true" || value === "false";
        default:
            return true;
    }
}

/**
 * What the control of a field shows.
 * @param field The field.
 * @param values The values.
 * @returns The value, "" for none.
 */
export function valueOf(field: DocumentFieldDefinitionDto, values: FieldValues): string {
    const value = values[field.key] ?? "";
    return fits(field, value) ? value : "";
}

/**
 * The values to send: one for every field of the type, none of another type.
 * @param fields The fields of the type.
 * @param values The values.
 * @returns The values in the order of the fields.
 */
export function fieldsToSend(fields: readonly DocumentFieldDefinitionDto[], values: FieldValues): DocumentFieldInputDto[] {
    return fields
        .map((field) => ({ key: field.key, value: valueOf(field, values).trim() || (field.kind === "Flag" ? "false" : "") }))
        .filter(({ value }) => value !== "");
}

/**
 * What is wrong with the value of a field (the server checks the same).
 * @param field The field.
 * @param values The values.
 * @returns The message, or null.
 */
export function fieldProblem(field: DocumentFieldDefinitionDto, values: FieldValues): MessageDescriptor | null {
    const value = valueOf(field, values).trim();
    if (field.isRequired && (value === "" || (field.kind === "Flag" && value !== "true"))) {
        return field.kind === "Flag" ? msg`Без цієї позначки документ не можна зберегти.` : msg`Заповніть це поле.`;
    }

    if (field.kind === "Number" && value !== "" && !isNumberText(value)) {
        return msg`Вкажіть число, наприклад 1250,50.`;
    }

    return null;
}

/**
 * Whether every field of the type may be sent.
 * @param fields The fields.
 * @param values The values.
 * @returns The answer.
 */
export function fieldsAreRight(fields: readonly DocumentFieldDefinitionDto[], values: FieldValues): boolean {
    return fields.every((field) => fieldProblem(field, values) === null);
}
