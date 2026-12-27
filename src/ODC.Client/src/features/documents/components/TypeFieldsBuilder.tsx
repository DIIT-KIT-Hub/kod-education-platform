import { useLingui } from "@lingui/react/macro";
import { ChevronDown, ChevronUp, ListPlus, Plus, Trash2 } from "lucide-react";
import { useRef, useState } from "react";
import type { DocumentFieldKind, DocumentFieldMeaning } from "@/shared/api/schema";
import { documentFieldKindNames } from "@/shared/i18n/display";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Checkbox } from "@/shared/ui/Checkbox";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Field } from "@/shared/ui/Field";
import { Select } from "@/shared/ui/Select";
import { Textarea } from "@/shared/ui/Textarea";
import { TextInput } from "@/shared/ui/TextInput";
import { fieldMeaningNames, meaningsOfKind } from "@/features/documents/lib/capture";
import { longestText } from "@/features/documents/lib/documentFields";
import {
    maxFields,
    maxLabelLength,
    maxOptions,
    meaningOf,
    moveField,
    problemsOf,
    type FieldDraft,
    type FieldDraftProblems,
} from "@/features/documents/lib/documentTypes";
import styles from "./TypeFieldsBuilder.module.css";

/**
 * Props of {@link TypeFieldsBuilder}.
 */
export interface TypeFieldsBuilderProps {
    /** The fields in their order. */
    readonly fields: readonly FieldDraft[];
    /** Whether to show what is wrong: once the person tried to save. */
    readonly checked: boolean;
    /** Called with the fields after a change. */
    readonly onChange: (fields: readonly FieldDraft[]) => void;
}

/** The kinds in the order of the list. */
const kinds = Object.keys(documentFieldKindNames) as DocumentFieldKind[];

/**
 * Composes the own fields of a document type: adds and removes them, changes their order with buttons that work from the
 * keyboard too, and sets the kind, the options, the length and whether a value is required.
 * @param props The props.
 * @returns The list with the button that adds a field.
 */
export function TypeFieldsBuilder({ fields, checked, onChange }: TypeFieldsBuilderProps) {
    const { t } = useLingui();
    const root = useRef<HTMLDivElement>(null);
    const [announced, setAnnounced] = useState("");
    const full = fields.length >= maxFields;

    /**
     * Gives the focus to an element once the list is drawn again.
     * @param selectors Where to look, the first enabled one wins.
     */
    function focusNext(...selectors: readonly string[]): void {
        requestAnimationFrame(() => {
            const found = selectors.map((selector) => root.current?.querySelector<HTMLInputElement | HTMLButtonElement>(selector));
            found.find((element) => element && !element.disabled)?.focus();
        });
    }

    /**
     * Adds an empty field at the end; its name takes the focus.
     */
    function add(): void {
        const id = crypto.randomUUID();
        onChange([...fields, { id, key: null, label: "", kind: "Text", isRequired: false, maxLength: "", options: "", meaning: null }]);
        focusNext(`[data-field="${id}"] input`);
    }

    /**
     * Changes a part of a field.
     * @param id The field.
     * @param part The new values.
     */
    function change(id: string, part: Partial<Omit<FieldDraft, "id" | "key">>): void {
        onChange(fields.map((field) => (field.id === id ? { ...field, ...part } : field)));
    }

    /**
     * Moves a field; the pressed button keeps the focus, at an end of the list its neighbour takes it.
     * @param index The place of the field.
     * @param offset -1 or 1.
     */
    function move(index: number, offset: -1 | 1): void {
        const field = fields[index];
        if (!field) {
            return;
        }

        const place = index + offset + 1;
        const count = fields.length;
        const name = nameOf(field, index);
        onChange(moveField(fields, index, offset));
        setAnnounced(t`${name}: місце ${place} з ${count}`);
        const inField = `[data-field="${field.id}"]`;
        focusNext(`${inField} [data-step="${offset}"]`, `${inField} [data-step="${-offset}"]`);
    }

    /**
     * Takes a field off the type; the button that adds one takes the focus.
     * @param index The place of the field.
     */
    function remove(index: number): void {
        const field = fields[index];
        if (!field) {
            return;
        }

        const name = nameOf(field, index);
        onChange(fields.filter((item) => item.id !== field.id));
        setAnnounced(t`Прибрано: ${name}`);
        focusNext("[data-add]");
    }

    /**
     * What a field is called here.
     * @param field The field.
     * @param index Its place.
     * @returns Its name, or its number while it has none.
     */
    function nameOf(field: FieldDraft, index: number): string {
        const number = index + 1;
        return field.label.trim() || t`Поле ${number}`;
    }

    return (
        <div ref={root} className={layout.stack}>
            {fields.length === 0 ? (
                <EmptyState
                    icon={ListPlus}
                    title={t`Власних полів немає`}
                    text={t`Додайте поля, які автор заповнюватиме в документах цього виду: контрагент, сума, термін дії…`}
                />
            ) : (
                <ol className={styles.fields}>
                    {fields.map((field, index) => {
                        const name = nameOf(field, index);
                        const problems: FieldDraftProblems = checked ? problemsOf(field, fields) : {};
                        const most = longestText[field.kind];
                        const meanings = meaningsOfKind[field.kind];
                        return (
                            <li key={field.id} className={styles.field} data-field={field.id}>
                                <div className={styles.head}>
                                    <h3 className={styles.title}>{name}</h3>
                                    <span className={styles.tools}>
                                        {fields.length > 1 && (
                                            <>
                                                <Button
                                                    variant="ghost"
                                                    size="sm"
                                                    iconOnly
                                                    icon={ChevronUp}
                                                    data-step={-1}
                                                    disabled={index === 0}
                                                    onClick={() => move(index, -1)}
                                                >
                                                    {t`Перемістити вище: ${name}`}
                                                </Button>
                                                <Button
                                                    variant="ghost"
                                                    size="sm"
                                                    iconOnly
                                                    icon={ChevronDown}
                                                    data-step={1}
                                                    disabled={index === fields.length - 1}
                                                    onClick={() => move(index, 1)}
                                                >
                                                    {t`Перемістити нижче: ${name}`}
                                                </Button>
                                            </>
                                        )}
                                        <Button variant="ghost" size="sm" iconOnly icon={Trash2} onClick={() => remove(index)}>
                                            {t`Прибрати поле: ${name}`}
                                        </Button>
                                    </span>
                                </div>
                                <div className={styles.parts}>
                                    <Field label={t`Назва поля`} required error={problems.label && t(problems.label)}>
                                        {(ids) => (
                                            <TextInput
                                                {...ids}
                                                value={field.label}
                                                maxLength={maxLabelLength}
                                                onChange={(event) => change(field.id, { label: event.target.value })}
                                            />
                                        )}
                                    </Field>
                                    <Field label={t`Тип поля`} required>
                                        {(ids) => (
                                            <Select
                                                {...ids}
                                                value={field.kind}
                                                onChange={(value) => change(field.id, { kind: value as DocumentFieldKind })}
                                                options={kinds.map((kind) => ({ value: kind, label: t(documentFieldKindNames[kind]) }))}
                                            />
                                        )}
                                    </Field>
                                    {most !== undefined && (
                                        <Field
                                            label={t`Найбільша довжина`}
                                            hint={t`Символів, до ${most}. Можна не вказувати.`}
                                            error={problems.maxLength && t(problems.maxLength)}
                                        >
                                            {(ids) => (
                                                <TextInput
                                                    {...ids}
                                                    className={styles.number}
                                                    value={field.maxLength}
                                                    inputMode="numeric"
                                                    maxLength={4}
                                                    onChange={(event) => change(field.id, { maxLength: event.target.value })}
                                                />
                                            )}
                                        </Field>
                                    )}
                                    {field.kind === "Choice" && (
                                        <Field
                                            label={t`Варіанти`}
                                            required
                                            hint={t`Кожен варіант — з нового рядка, до ${maxOptions}.`}
                                            error={problems.options && t(problems.options)}
                                            className={styles.whole}
                                        >
                                            {(ids) => (
                                                <Textarea
                                                    {...ids}
                                                    rows={4}
                                                    value={field.options}
                                                    onChange={(event) => change(field.id, { options: event.target.value })}
                                                />
                                            )}
                                        </Field>
                                    )}
                                    {meanings && (
                                        <Field
                                            label={t`Що шукати у файлі`}
                                            hint={t`Кабінет запропонує авторові значення цього поля з тексту файлу.`}
                                            error={problems.meaning && t(problems.meaning)}
                                        >
                                            {(ids) => (
                                                <Select
                                                    {...ids}
                                                    value={meaningOf(field) ?? ""}
                                                    onChange={(value) =>
                                                        change(field.id, { meaning: value === "" ? null : (value as DocumentFieldMeaning) })
                                                    }
                                                    options={[
                                                        { value: "", label: t({ message: "Нічого", context: "field-meaning" }) },
                                                        ...meanings.map((meaning) => ({
                                                            value: meaning,
                                                            label: t(fieldMeaningNames[meaning]),
                                                        })),
                                                    ]}
                                                />
                                            )}
                                        </Field>
                                    )}
                                    <div className={styles.whole}>
                                        <Checkbox
                                            checked={field.isRequired}
                                            onChange={(event) => change(field.id, { isRequired: event.target.checked })}
                                            hint={
                                                field.kind === "Flag"
                                                    ? t`Документ не можна зберегти, доки позначку не поставлено.`
                                                    : t`Документ не можна зберегти без значення.`
                                            }
                                        >
                                            {t`Обов'язкове`}
                                        </Checkbox>
                                    </div>
                                </div>
                            </li>
                        );
                    })}
                </ol>
            )}
            <div>
                <Button variant="secondary" icon={Plus} data-add disabled={full} onClick={add}>
                    {t`Додати поле`}
                </Button>
            </div>
            {full && <p className={[layout.textSm, layout.muted].join(" ")}>{t`Додано найбільшу кількість полів: ${maxFields}.`}</p>}
            <span className={layout.visuallyHidden} role="status">
                {announced}
            </span>
        </div>
    );
}
