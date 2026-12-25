import { useLingui } from "@lingui/react/macro";
import type { DocumentFieldValueDto } from "@/shared/api/schema";
import { formattingLocale } from "@/shared/i18n/format";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { DocumentTags } from "./DocumentTags";
import styles from "./DocumentOwnDetails.module.css";

/**
 * Props of {@link DocumentOwnDetails}.
 */
export interface DocumentOwnDetailsProps {
    /** The values of the type's own fields, each with the name the field had when the document was saved. */
    readonly fields: readonly DocumentFieldValueDto[];
    /** The tags. */
    readonly tags: readonly string[];
}

/**
 * The part of a document's details that depends on its type — the values of the own fields — and its tags.
 * @param props The props.
 * @returns The details, or nothing when the document has neither.
 */
export function DocumentOwnDetails({ fields, tags }: DocumentOwnDetailsProps) {
    const { t } = useLingui();
    const english = formattingLocale().startsWith("en");
    if (fields.length === 0 && tags.length === 0) {
        return null;
    }

    /**
     * Writes a value as people read it.
     * @param field The field with its value.
     * @returns The text.
     */
    function display({ kind, value }: DocumentFieldValueDto): string {
        switch (kind) {
            case "Flag":
                return value === "true"
                    ? t({ message: "Так", context: "document-field" })
                    : t({ message: "Ні", context: "document-field" });
            case "Date": {
                const [year = "", month = "", day = ""] = value.split("-");
                const separator = english ? "/" : ".";
                return [day, month, year].join(separator);
            }

            case "Number":
                // Only the separator changes: a number may be longer than what a JavaScript number holds exactly.
                return english ? value : value.replace(".", ",");
            default:
                return value;
        }
    }

    return (
        <div className={styles.details}>
            {fields.length > 0 && (
                <DescriptionList
                    items={fields.map((field) => [
                        field.label,
                        <span key={field.key} className={styles.text}>
                            {display(field)}
                        </span>,
                    ])}
                />
            )}
            <DocumentTags tags={tags} linked />
        </div>
    );
}
