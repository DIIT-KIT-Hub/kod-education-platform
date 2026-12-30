import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import type { DocumentFieldDefinitionDto, DocumentTemplateOptionDto, TemplateOptionFieldDto } from "@/shared/api/schema";

/** What the cabinet fills in by itself, by the key of the place (matches the server's TemplateFields). */
const automaticNames: Readonly<Record<string, MessageDescriptor>> = {
    number: msg({ message: "номер", context: "template-field" }),
    date: msg({ message: "дата", context: "template-field" }),
    date_long: msg({ message: "дата", context: "template-field" }),
    author_name: msg({ message: "автор", context: "template-field" }),
    author_position: msg({ message: "посада автора", context: "template-field" }),
    unit: msg({ message: "підрозділ", context: "template-field" }),
    organization: msg({ message: "організація", context: "template-field" }),
};

/** The name and the position of each signer have places of their own; here all of them are one thing. */
const signersName = msg({ message: "підписанти", context: "template-field" });
const signerPlace = /^signer\d+_(?:name|position)$/u;

/**
 * Names what the cabinet fills in by itself, each thing once: the day in digits and in words is one day.
 * @param fields The places of a template.
 * @param translate Turns a message into the language of the interface.
 * @returns The names in the order of the file; a place this version does not know keeps the server's name.
 */
export function automaticParts(
    fields: readonly TemplateOptionFieldDto[],
    translate: (message: MessageDescriptor) => string,
): readonly string[] {
    const names = fields
        .filter(({ source }) => source === "Automatic")
        .map(({ key, label }) => {
            const known = signerPlace.test(key) ? signersName : automaticNames[key];
            return known ? translate(known) : label;
        });
    return [...new Set(names)];
}

/**
 * The own fields of a type as the form shows them while its document is made from a template.
 */
export interface SplitFields {
    /** The fields the template holds, in the order of the type: they stand under the template. */
    readonly held: readonly DocumentFieldDefinitionDto[];
    /** The other ones: they stay among the details. */
    readonly rest: readonly DocumentFieldDefinitionDto[];
}

/**
 * Splits the own fields of a type by whether a template holds them.
 * @param fields The fields of the type.
 * @param template The chosen template, or null while there is none.
 * @returns The two parts; without a template every field stays among the details.
 */
export function splitFields(fields: readonly DocumentFieldDefinitionDto[], template: DocumentTemplateOptionDto | null): SplitFields {
    const keys = new Set(template?.fields.filter(({ source }) => source === "TypeField").map(({ key }) => key));
    return { held: fields.filter(({ key }) => keys.has(key)), rest: fields.filter(({ key }) => !keys.has(key)) };
}
