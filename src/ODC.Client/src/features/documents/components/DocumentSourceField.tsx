import { useLingui } from "@lingui/react/macro";
import { Files } from "lucide-react";
import type { ReactNode, RefObject } from "react";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { ButtonLink } from "@/shared/ui/Button";
import { Field } from "@/shared/ui/Field";
import { Segmented } from "@/shared/ui/Segmented";
import { Select } from "@/shared/ui/Select";
import type { DeferredTextHandle } from "@/features/documents/hooks/useDeferredText";
import { withUntold, type DocumentSource } from "@/features/documents/lib/documentSource";
import { hasUnfilledPlaces } from "@/features/documents/lib/starterTexts";
import { DocumentTextEditor, type StarterText } from "./DocumentTextEditor";

/**
 * Props of {@link DocumentSourceField}.
 */
export interface DocumentSourceFieldProps {
    /** The source as the form holds it. */
    readonly source: DocumentSource;
    /** The templates of every type, or null until they are read. */
    readonly templates: readonly { readonly value: string; readonly label: string }[] | null;
    /** The ready-made text of the chosen type, or null when it has none. */
    readonly starter: StarterText | null;
    /** Whether the person tried to save already: what is missing is marked then. */
    readonly checked: boolean;
    /** Gives the form what was typed in the editor and is not in the source yet. */
    readonly textRef: RefObject<DeferredTextHandle | null>;
    /** Called with the source after a change. */
    readonly onChange: (source: DocumentSource) => void;
    /** Called with a chosen template: it brings the type of the document with it. */
    readonly onTemplate: (templateId: string) => void;
    /** What is filled in for the chosen template, right under it. */
    readonly templateFields: ReactNode;
    /** The field of an uploaded file. */
    readonly children: ReactNode;
}

/**
 * Chooses where the file of a document comes from — uploaded, made from a template or written here — and shows what the
 * choice needs. All three ways are always offered: without templates the second one says what a template is and who adds it.
 * @param props The props.
 * @returns The fields.
 */
export function DocumentSourceField({
    source,
    templates,
    starter,
    checked,
    textRef,
    onChange,
    onTemplate,
    templateFields,
    children,
}: DocumentSourceFieldProps) {
    const { t } = useLingui();
    const { kind } = source;
    const chosen = templates?.some(({ value }) => value === source.templateId) ? source.templateId : "";

    return (
        <div className={layout.stack}>
            <Segmented
                label={t`Звідки взяти файл`}
                value={kind}
                onChange={(next) => onChange({ ...withUntold(source, textRef.current), kind: next })}
                options={[
                    { value: "file", label: t`Завантажити файл` },
                    { value: "template", label: t`Створити з шаблону` },
                    { value: "text", label: t`Написати текст` },
                ]}
            />
            {kind === "file" && children}
            {kind === "template" && templates?.length === 0 && <NoTemplates />}
            {kind === "template" && templates?.length !== 0 && (
                <>
                    <Field
                        label={t`Шаблон документа`}
                        required
                        hint={t`Шаблон визначає й вид документа: кабінет обере його сам.`}
                        error={checked && templates && !chosen ? t`Оберіть шаблон.` : undefined}
                    >
                        {(ids) => (
                            <Select
                                {...ids}
                                value={chosen}
                                onChange={onTemplate}
                                placeholder={t`Оберіть шаблон`}
                                disabled={templates === null}
                                options={templates ?? []}
                            />
                        )}
                    </Field>
                    {templateFields}
                </>
            )}
            {kind === "text" && (
                <>
                    <DocumentTextEditor
                        textRef={textRef}
                        initialHtml={source.bodyHtml}
                        label={t`Текст документа`}
                        placeholder={t`Почніть писати`}
                        starter={starter}
                        invalid={checked && !source.bodyHtml}
                        onChange={(bodyHtml) => onChange({ ...source, bodyHtml })}
                    />
                    {hasUnfilledPlaces(source.bodyHtml) && (
                        <Alert tone="outline">{t`Замініть кожен текст у квадратних дужках, як-от «[вкажіть строк]», своїми даними.`}</Alert>
                    )}
                    <p className={[layout.textSm, layout.muted].join(" ")}>
                        {t`Кабінет збереже текст як PDF. Зображення, посилання й кольори до нього не потрапляють.`}
                    </p>
                </>
            )}
        </div>
    );
}

/**
 * Says what a template is while the organization has none, and where one is added.
 * @returns The explanation.
 */
function NoTemplates() {
    const { t } = useLingui();
    const canAdd = hasPermission(useCurrentUser(), Permissions.documentsTypes);
    return (
        <>
            <Alert tone="outline" title={t`Шаблонів ще немає`}>
                <p>{t`Шаблон — це файл DOCX із позначками, на місце яких кабінет підставляє назву, номер, дату та інші дані.`}</p>
                <p>
                    {canAdd
                        ? t`Додайте його на сторінці виду документа, для якого він потрібен.`
                        : t`Щоб в організації з'явився шаблон, зверніться до адміністратора.`}
                </p>
            </Alert>
            {canAdd && (
                <div>
                    <ButtonLink to="/admin/document-types" variant="secondary" icon={Files}>
                        {t`Види документів`}
                    </ButtonLink>
                </div>
            )}
        </>
    );
}
