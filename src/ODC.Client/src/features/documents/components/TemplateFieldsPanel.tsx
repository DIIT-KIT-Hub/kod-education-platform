import { useLingui } from "@lingui/react/macro";
import { useId } from "react";
import type { DocumentFieldDefinitionDto, DocumentTemplateOptionDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import type { FieldValues } from "@/shared/documents/documentFields";
import { automaticParts } from "@/features/documents/lib/templateFields";
import { DocumentTypeFields } from "@/shared/documents/DocumentTypeFields";
import styles from "./TemplateFieldsPanel.module.css";

/**
 * Props of {@link TemplateFieldsPanel}.
 */
export interface TemplateFieldsPanelProps {
    /** The chosen template with the places its file holds. */
    readonly template: DocumentTemplateOptionDto;
    /** The own fields of the type the template holds. */
    readonly fields: readonly DocumentFieldDefinitionDto[];
    /** The values by the keys of the fields. */
    readonly values: FieldValues;
    /** Whether to show what is wrong: once the person tried to save. */
    readonly checked: boolean;
    /** Called with the values after a change. */
    readonly onChange: (values: FieldValues) => void;
}

/**
 * Shows what goes into a template: the fields the author fills in here, the title, which stands among the details, and what
 * the cabinet puts in by itself.
 * @param props The props.
 * @returns The panel.
 */
export function TemplateFieldsPanel({ template, fields, values, checked, onChange }: TemplateFieldsPanelProps) {
    const { t } = useLingui();
    const titleId = useId();
    const automatic = automaticParts(template.fields, t).join(", ");
    const quiet = [layout.textSm, layout.muted].join(" ");

    return (
        <section className={styles.panel} aria-labelledby={titleId}>
            <h3 id={titleId} className={styles.title}>
                {fields.length > 0 ? t`Заповніть поля шаблону` : t`Що буде в документі`}
            </h3>
            {fields.length > 0 ? (
                <div className={styles.fields}>
                    <DocumentTypeFields fields={fields} values={values} checked={checked} onChange={onChange} wideClass={styles.wide} />
                </div>
            ) : (
                <p className={quiet}>{t`У цьому шаблоні немає полів, які треба заповнити тут.`}</p>
            )}
            {template.fields.some(({ source }) => source === "Title") && (
                <p className={quiet}>{t`Назву документа кабінет візьме з розділу «Реквізити» нижче.`}</p>
            )}
            {automatic !== "" && <p className={quiet}>{t`Кабінет підставить сам: ${automatic}.`}</p>}
        </section>
    );
}
