import { Plural, useLingui } from "@lingui/react/macro";
import { X } from "lucide-react";
import { Link } from "react-router";
import type { DocumentTypeOptionDto, ImportedFileDto } from "@/shared/api/schema";
import { formatFileSize } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DatePicker } from "@/shared/ui/DatePicker";
import { Disclosure } from "@/shared/ui/Disclosure";
import { Field } from "@/shared/ui/Field";
import { Select } from "@/shared/ui/Select";
import { TextInput } from "@/shared/ui/TextInput";
import { importFieldsOf, isSignatureName, keepFieldValues, type ImportItem } from "@/features/documents/lib/importFiles";
import { maxAnnexTitle } from "@/features/documents/api/annexesApi";
import { CounterpartiesField } from "./CounterpartiesField";
import { DocumentTypeFields } from "@/shared/documents/DocumentTypeFields";
import { ImportedSignatures } from "./ImportedSignatures";
import { TagsField } from "./TagsField";
import styles from "./ImportItemCard.module.css";

/**
 * Props of {@link ImportItemCard}.
 */
export interface ImportItemCardProps {
    /** The document. */
    readonly item: ImportItem;
    /** The other files that may be its original, by the keys of their rows. */
    readonly originals: readonly { readonly key: string; readonly name: string }[];
    /** The types a document may have. */
    readonly types: readonly DocumentTypeOptionDto[];
    /** The type of the documents that name none of their own, or an empty string. */
    readonly commonTypeId: string;
    /** Whether the person may look for counterparties in the directory. */
    readonly findsCounterparties: boolean;
    /** What the server said of the file, once it was checked. */
    readonly line: ImportedFileDto | undefined;
    /** Whether something is under way or the import is over. */
    readonly locked: boolean;
    /** Changes what the document is registered with. */
    readonly onChange: (changes: Partial<ImportItem>) => void;
    /** Pairs the file with another original, or parts them (null). */
    readonly onPair: (originalKey: string | null) => void;
    /** Takes the document off. */
    readonly onRemove: () => void;
}

/** The value of the choice that keeps the original the file is paired with. */
const pairedValue = "paired";

/**
 * A document of an import: its files, then what the server found in them and what the document will be registered with.
 * @param props The props.
 * @returns The row.
 */
export function ImportItemCard({
    item,
    originals,
    types,
    commonTypeId,
    findsCounterparties,
    line,
    locked,
    onChange,
    onPair,
    onRemove,
}: ImportItemCardProps) {
    const { t } = useLingui();
    const fields = importFieldsOf(item.typeId, commonTypeId, types);
    const refused = Boolean(line?.errorCode);
    const imported = line?.documentId;
    const name = item.signed.name;
    const number = line?.registrationNumber ?? "";
    const annexes = Math.max(0, (line?.contents.length ?? 0) - 1);
    return (
        <Card
            headingLevel={3}
            title={<span className={styles.names}>{name}</span>}
            subtitle={formatFileSize(item.signed.size)}
            actions={
                !locked && (
                    <Button variant="ghost" icon={X} iconOnly onClick={onRemove}>
                        {t`Прибрати файл ${name}`}
                    </Button>
                )
            }
        >
            <div className={styles.fields}>
                {(isSignatureName(name) || item.original) && (
                    <Field
                        className={styles.whole}
                        label={t`Оригінал`}
                        hint={t`Потрібен, лише коли підпис зберігали окремо від документа.`}
                    >
                        {(ids) => (
                            <Select
                                {...ids}
                                disabled={locked}
                                value={item.original ? pairedValue : ""}
                                onChange={(value) => {
                                    if (value !== pairedValue) {
                                        onPair(value || null);
                                    }
                                }}
                                options={[
                                    { value: "", label: t`Документ міститься в самому файлі` },
                                    ...(item.original ? [{ value: pairedValue, label: item.original.name }] : []),
                                    ...originals.map((original) => ({ value: original.key, label: original.name })),
                                ]}
                            />
                        )}
                    </Field>
                )}
                {line && !refused && !imported && (
                    <>
                        <Field className={styles.whole} label={t`Назва`} hint={t`Якщо не вказати, назвою стане ім'я файлу.`}>
                            {(ids) => (
                                <TextInput
                                    {...ids}
                                    value={item.title}
                                    maxLength={maxAnnexTitle}
                                    disabled={locked}
                                    onChange={(event) => onChange({ title: event.currentTarget.value })}
                                />
                            )}
                        </Field>
                        <Field label={t`Вид документа`}>
                            {(ids) => (
                                <Select
                                    {...ids}
                                    disabled={locked}
                                    value={item.typeId}
                                    onChange={(typeId) =>
                                        onChange({
                                            typeId,
                                            fields: keepFieldValues(fields, importFieldsOf(typeId, commonTypeId, types), item.fields),
                                        })
                                    }
                                    options={[
                                        { value: "", label: t`Як для всіх` },
                                        ...types.filter((type) => type.isActive).map((type) => ({ value: type.id, label: type.name })),
                                    ]}
                                />
                            )}
                        </Field>
                        <Field label={t`Дата документа`} hint={t`Дата, зазначена в самому документі`}>
                            {(ids) => (
                                <DatePicker {...ids} value={item.documentDate} onChange={(documentDate) => onChange({ documentDate })} />
                            )}
                        </Field>
                        <DocumentTypeFields
                            checked
                            fields={fields}
                            values={item.fields}
                            onChange={(values) => onChange({ fields: values })}
                            wideClass={styles.whole}
                        />
                        {findsCounterparties && (
                            <CounterpartiesField
                                className={styles.whole}
                                counterparties={item.counterparties}
                                onChange={(counterparties) => onChange({ counterparties })}
                            />
                        )}
                        <TagsField
                            className={styles.whole}
                            label={t`Теги`}
                            hint={t`Після імпорту теги змінити не можна.`}
                            tags={item.tags}
                            onChange={(tags) => onChange({ tags })}
                        />
                    </>
                )}
            </div>
            {line && (
                <div className={styles.found}>
                    {refused && (
                        <Alert tone="danger" title={t`Цей файл не буде імпортовано`}>
                            {line.error}
                        </Alert>
                    )}
                    {imported && (
                        <Alert tone="outline" title={t`Документ імпортовано`}>
                            <Link className={layout.link} to={`/documents/${imported}`}>
                                {t`Відкрити документ № ${number}`}
                            </Link>
                        </Alert>
                    )}
                    {annexes > 0 && (
                        <p className={[layout.textSm, layout.muted].join(" ")}>
                            <Plural
                                value={annexes}
                                one="У контейнері є ще # файл. Він стане додатком."
                                few="У контейнері є ще # файли. Вони стануть додатками."
                                many="У контейнері є ще # файлів. Вони стануть додатками."
                                other="У контейнері є ще # файлу. Вони стануть додатками."
                            />
                        </p>
                    )}
                    {line.signatures.length > 0 && (
                        <Disclosure title={t`Підписи у файлі`} open={!imported}>
                            <ImportedSignatures signatures={line.signatures} format={line.format} />
                        </Disclosure>
                    )}
                </div>
            )}
        </Card>
    );
}
