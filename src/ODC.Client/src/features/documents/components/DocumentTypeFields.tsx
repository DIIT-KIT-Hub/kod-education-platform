import { useLingui } from "@lingui/react/macro";
import type { ReactNode } from "react";
import type { DocumentFieldDefinitionDto } from "@/shared/api/schema";
import { Checkbox } from "@/shared/ui/Checkbox";
import { DatePicker } from "@/shared/ui/DatePicker";
import { Field, type FieldControlProps } from "@/shared/ui/Field";
import { Select } from "@/shared/ui/Select";
import { Textarea } from "@/shared/ui/Textarea";
import { TextInput } from "@/shared/ui/TextInput";
import { fieldProblem, longestNumber, longestText, valueOf, type FieldValues } from "@/features/documents/lib/documentFields";

/**
 * Props of {@link DocumentTypeFields}.
 */
export interface DocumentTypeFieldsProps {
    /** The fields of the chosen type, in their order. */
    readonly fields: readonly DocumentFieldDefinitionDto[];
    /** The values by the keys of the fields. */
    readonly values: FieldValues;
    /** Whether to show what is wrong: once the person tried to save. */
    readonly checked: boolean;
    /** Called with the values after a change. */
    readonly onChange: (values: FieldValues) => void;
    /** The class of a field that takes the whole width of the form. */
    readonly wideClass: string | undefined;
    /** What stands right under the control of a field (a proposal from the file). */
    readonly below?: (field: DocumentFieldDefinitionDto) => ReactNode;
}

/**
 * The own fields of a document's type, to be filled in by its author. They stand in the grid of the form that shows them.
 * @param props The props.
 * @returns The fields; nothing for a type without any.
 */
export function DocumentTypeFields({ fields, values, checked, onChange, wideClass, below }: DocumentTypeFieldsProps) {
    const { t } = useLingui();

    /**
     * Shows a field.
     * @param field The field.
     * @returns The control with its label.
     */
    function show(field: DocumentFieldDefinitionDto): ReactNode {
        const value = valueOf(field, values);
        const problem = checked ? fieldProblem(field, values) : null;
        const error = problem ? t(problem) : undefined;
        const set = (next: string) => onChange({ ...values, [field.key]: next });

        if (field.kind === "Flag") {
            return (
                <Field key={field.key} label={field.label} required={field.isRequired} error={error}>
                    {(ids) => (
                        <Checkbox {...ids} checked={value === "true"} onChange={(event) => set(String(event.target.checked))}>
                            {t({ message: "Так", context: "document-field" })}
                        </Checkbox>
                    )}
                </Field>
            );
        }

        return (
            <Field
                key={field.key}
                label={field.label}
                required={field.isRequired}
                error={error}
                className={field.kind === "Multiline" ? wideClass : undefined}
            >
                {(ids) => (
                    <>
                        {control(field, value, set, ids)}
                        {below?.(field)}
                    </>
                )}
            </Field>
        );
    }

    /**
     * The control of a field.
     * @param field The field.
     * @param value Its value.
     * @param set Changes the value.
     * @param ids What wires the control to its label, hint and error.
     * @returns The control.
     */
    function control(field: DocumentFieldDefinitionDto, value: string, set: (next: string) => void, ids: FieldControlProps): ReactNode {
        switch (field.kind) {
            case "Multiline":
                return (
                    <Textarea
                        {...ids}
                        value={value}
                        maxLength={field.maxLength ?? longestText.Multiline}
                        onChange={(event) => set(event.target.value)}
                    />
                );
            case "Date":
                return <DatePicker {...ids} value={value} onChange={set} />;
            case "Choice":
                return (
                    <Select
                        {...ids}
                        value={value}
                        onChange={set}
                        placeholder={t`Оберіть зі списку`}
                        options={[
                            // An optional choice can be taken back.
                            ...(field.isRequired ? [] : [{ value: "", label: t`Не вказано` }]),
                            ...field.options.map((option) => ({ value: option, label: option })),
                        ]}
                    />
                );
            case "Number":
                return (
                    <TextInput
                        {...ids}
                        value={value}
                        inputMode="decimal"
                        maxLength={longestNumber}
                        onChange={(event) => set(event.target.value)}
                    />
                );
            default:
                return (
                    <TextInput
                        {...ids}
                        value={value}
                        maxLength={field.maxLength ?? longestText.Text}
                        onChange={(event) => set(event.target.value)}
                    />
                );
        }
    }

    return fields.map(show);
}
