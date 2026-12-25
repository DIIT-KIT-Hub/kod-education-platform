import { useLingui } from "@lingui/react/macro";
import type { ReactNode } from "react";
import layout from "@/shared/styles/layout.module.css";
import { Field } from "@/shared/ui/Field";
import { Segmented } from "@/shared/ui/Segmented";
import { Select } from "@/shared/ui/Select";
import type { DocumentSource } from "@/features/documents/lib/documentSource";
import { DocumentTextEditor } from "./DocumentTextEditor";

/**
 * Props of {@link DocumentSourceField}.
 */
export interface DocumentSourceFieldProps {
    /** The source as the form holds it. */
    readonly source: DocumentSource;
    /** The templates of the chosen type. */
    readonly templates: readonly { readonly value: string; readonly label: string }[];
    /** Whether the person tried to save already: what is missing is marked then. */
    readonly checked: boolean;
    /** Called with the source after a change. */
    readonly onChange: (source: DocumentSource) => void;
    /** The field of an uploaded file. */
    readonly children: ReactNode;
}

/**
 * Chooses where the file of a document comes from — uploaded, made from a template of the type or written here — and shows
 * what the choice needs. Templates are offered only for a type that has some.
 * @param props The props.
 * @returns The fields.
 */
export function DocumentSourceField({ source, templates, checked, onChange, children }: DocumentSourceFieldProps) {
    const { t } = useLingui();
    const { kind } = source;
    const hasTemplates = templates.length > 0;
    const chosen = templates.some(({ value }) => value === source.templateId) ? source.templateId : "";

    return (
        <div className={layout.stack}>
            <Segmented
                label={t`Звідки взяти файл`}
                value={kind}
                onChange={(next) => onChange({ ...source, kind: next })}
                options={[
                    { value: "file", label: t`Завантажити файл` },
                    ...(hasTemplates || kind === "template" ? [{ value: "template" as const, label: t`Створити з шаблону` }] : []),
                    { value: "text", label: t`Написати текст` },
                ]}
            />
            {kind === "file" && children}
            {kind === "template" && (
                <Field
                    label={t`Шаблон документа`}
                    required
                    hint={t`Кабінет підставить у шаблон реквізити й поля, які Ви заповните нижче.`}
                    error={
                        hasTemplates
                            ? checked && !chosen
                                ? t`Оберіть шаблон.`
                                : undefined
                            : t`Для цього виду документа немає шаблонів. Оберіть інший вид або завантажте файл.`
                    }
                >
                    {(ids) => (
                        <Select
                            {...ids}
                            value={chosen}
                            onChange={(templateId) => onChange({ ...source, templateId })}
                            placeholder={t`Оберіть шаблон`}
                            disabled={!hasTemplates}
                            options={[...templates]}
                        />
                    )}
                </Field>
            )}
            {kind === "text" && (
                <>
                    <DocumentTextEditor
                        initialHtml={source.bodyHtml}
                        label={t`Текст документа`}
                        placeholder={t`Почніть писати текст документа`}
                        invalid={checked && !source.bodyHtml}
                        onChange={(bodyHtml) => onChange({ ...source, bodyHtml })}
                    />
                    <p className={[layout.textSm, layout.muted].join(" ")}>
                        {t`Кабінет збереже текст як PDF. Зображення, посилання й кольори до нього не потрапляють.`}
                    </p>
                </>
            )}
        </div>
    );
}
