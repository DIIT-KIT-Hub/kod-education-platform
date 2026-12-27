import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import type { DocumentTypeLetterheadDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { Checkbox } from "@/shared/ui/Checkbox";
import { Field } from "@/shared/ui/Field";
import { Select } from "@/shared/ui/Select";
import { TextInput } from "@/shared/ui/TextInput";
import { letterheadsQuery } from "@/features/documents/api/letterheadsApi";
import { maxFields, type FieldDraft } from "@/features/documents/lib/documentTypes";
import { chooseLetterhead, letterheadLimits, letterheadSwitches, missingFieldsOf } from "@/features/documents/lib/letterheads";

/**
 * Props of {@link TypeLetterhead}.
 */
export interface TypeLetterheadProps {
    /** The choice of the type; null prints a text without a letterhead. */
    readonly value: DocumentTypeLetterheadDto | null;
    /** Called with the changed choice. */
    readonly onChange: (value: DocumentTypeLetterheadDto | null) => void;
    /** The own fields of the type. */
    readonly fields: readonly FieldDraft[];
    /** Called with a field the letterhead reads, to add it to the type. */
    readonly onAddField: (field: FieldDraft) => void;
}

/**
 * The letterhead of a type of documents and what is printed on it beside the letterhead itself.
 * @param props The props.
 * @returns The section of the type's form.
 */
export function TypeLetterhead({ value, onChange, fields, onAddField }: TypeLetterheadProps) {
    const { t } = useLingui();
    const letterheads = useQuery(letterheadsQuery);
    const known = letterheads.data ?? [];
    const chosen = known.find((letterhead) => letterhead.id === value?.letterheadId);
    const missing = chosen ? missingFieldsOf(chosen.kind, new Set(fields.map(({ key }) => key))) : [];
    const options = [
        { value: "", label: t`Без бланка` },
        // The chosen letterhead stays on offer while its name is not known here.
        ...(value && !chosen ? [{ value: value.letterheadId, label: t`Обраний бланк` }] : []),
        ...known
            .filter((letterhead) => letterhead.isActive || letterhead.id === value?.letterheadId)
            .map((letterhead) => ({ value: letterhead.id, label: letterhead.name })),
    ];

    /**
     * Chooses another letterhead. The details stay as they are unless a letter takes the place of another kind, or the reverse.
     * @param id The letterhead, or an empty text for none.
     */
    function choose(id: string): void {
        const next = known.find((letterhead) => letterhead.id === id);
        if (!next) {
            onChange(id === "" ? null : value);
            return;
        }

        const sameDetails = value && chosen && (chosen.kind === "Letter") === (next.kind === "Letter");
        onChange(sameDetails ? { ...value, letterheadId: next.id } : chooseLetterhead(next, value));
    }

    return (
        <Card
            title={t`Бланк`}
            subtitle={t`На ньому кабінет друкує документи, текст яких написано в редакторі. Завантажених файлів і файлів із шаблонів DOCX бланк не змінює.`}
        >
            <div className={layout.stack}>
                <Field
                    label={t`Бланк для документів із редактора`}
                    hint={
                        letterheads.data?.length === 0
                            ? t`Бланків ще немає. Створіть їх на сторінці «Бланки» серед видів документів.`
                            : t`Уже сформовані файли не змінюються, доки автор не сформує документ знову.`
                    }
                >
                    {(ids) => <Select {...ids} value={value?.letterheadId ?? ""} onChange={choose} options={options} />}
                </Field>
                {value && chosen && (
                    <>
                        {chosen.kind === "General" && (
                            <Field label={t`Назва виду на бланку`} hint={t`Наприклад, НАКАЗ. Без назви цей рядок не друкується.`}>
                                {(ids) => (
                                    <TextInput
                                        {...ids}
                                        value={value.kindName ?? ""}
                                        maxLength={letterheadLimits.kindName}
                                        onChange={(event) => onChange({ ...value, kindName: event.target.value || null })}
                                    />
                                )}
                            </Field>
                        )}
                        {chosen.kind !== "Letter" && (
                            <Field label={t`Місце складання`} hint={t`Наприклад, Київ. Без назви цей рядок не друкується.`}>
                                {(ids) => (
                                    <TextInput
                                        {...ids}
                                        value={value.place ?? ""}
                                        maxLength={letterheadLimits.place}
                                        onChange={(event) => onChange({ ...value, place: event.target.value || null })}
                                    />
                                )}
                            </Field>
                        )}
                        <div className={layout.stack} role="group" aria-label={t`Реквізити на бланку`}>
                            {letterheadSwitches
                                .filter(({ onlyLetter }) => !onlyLetter || chosen.kind === "Letter")
                                .map(({ key, label, hint }) => (
                                    <Checkbox
                                        key={key}
                                        checked={value[key]}
                                        hint={t(hint)}
                                        onChange={(event) => onChange({ ...value, [key]: event.target.checked })}
                                    >
                                        {t(label)}
                                    </Checkbox>
                                ))}
                        </div>
                        {missing.length > 0 && (
                            <div className={layout.stack} role="group" aria-label={t`Поля для бланка`}>
                                <p className={[layout.textSm, layout.muted].join(" ")}>
                                    {t`Щоб автор сам вписував реквізит, додайте для нього власне поле. Заповнене поле друкується замість даних кабінету.`}
                                </p>
                                <div className={layout.cluster}>
                                    {missing.map(({ key, label, kind }) => (
                                        <Button
                                            key={key}
                                            variant="secondary"
                                            size="sm"
                                            icon={Plus}
                                            disabled={fields.length >= maxFields}
                                            onClick={() =>
                                                onAddField({
                                                    id: crypto.randomUUID(),
                                                    key,
                                                    label: t(label),
                                                    kind,
                                                    isRequired: false,
                                                    maxLength: "",
                                                    options: "",
                                                    meaning: null,
                                                })
                                            }
                                        >
                                            {t(label)}
                                        </Button>
                                    ))}
                                </div>
                            </div>
                        )}
                    </>
                )}
            </div>
        </Card>
    );
}
