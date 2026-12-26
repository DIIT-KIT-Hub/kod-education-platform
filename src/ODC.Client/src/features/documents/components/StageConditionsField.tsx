import { useLingui } from "@lingui/react/macro";
import { Plus, X } from "lucide-react";
import type { DocumentTypeOptionDto, StageConditionDto, StageConditionOperator, UnitOptionDto } from "@/shared/api/schema";
import { insideQuotes } from "@/shared/lib/quotes";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Field } from "@/shared/ui/Field";
import { Select, type SelectOption } from "@/shared/ui/Select";
import { TextInput } from "@/shared/ui/TextInput";
import { longestNumber } from "@/features/documents/lib/documentFields";
import {
    conditionProblem,
    emptyCondition,
    maxConditions,
    maxConditionValues,
    operatorNames,
    operatorsOf,
    type ConditionField,
} from "@/features/documents/lib/stageConditions";
import styles from "./StageConditionsField.module.css";

/**
 * What the conditions of a route are made of.
 */
export interface ConditionChoices {
    /** What a condition may ask of. */
    readonly fields: readonly ConditionField[];
    /** The units a condition may name. */
    readonly units: readonly UnitOptionDto[];
    /** The types of documents a condition may name. */
    readonly types: readonly DocumentTypeOptionDto[];
}

/**
 * Props of {@link StageConditionsField}.
 */
export interface StageConditionsFieldProps {
    /** The number of the stage. */
    readonly number: number;
    /** Its conditions. */
    readonly conditions: readonly StageConditionDto[];
    /** What they are made of. */
    readonly choices: ConditionChoices;
    /** Whether to show what is wrong: the person tried to save. */
    readonly checked: boolean;
    /** Called with the changed conditions. */
    readonly onChange: (conditions: readonly StageConditionDto[]) => void;
}

/**
 * The conditions of a stage of a base route: a document that does not meet all of them goes along the route without the stage.
 * @param props The props.
 * @returns The conditions with a button that adds one.
 */
export function StageConditionsField({ number, conditions, choices, checked, onChange }: StageConditionsFieldProps) {
    const { t } = useLingui();
    return (
        <div className={layout.stackSm} role="group" aria-label={t`Умови етапу ${number}`}>
            {conditions.length > 0 && (
                <p className={[layout.textSm, layout.muted].join(" ")}>
                    {conditions.length > 1
                        ? t`Етап буде в маршруті, лише якщо документ відповідає всім умовам.`
                        : t`Етап буде в маршруті, лише якщо документ відповідає умові.`}
                </p>
            )}
            {conditions.map((condition, index) => (
                <ConditionRow
                    // The conditions have no identity of their own, and none of the controls keeps a state of its own.
                    key={index}
                    number={index + 1}
                    condition={condition}
                    choices={choices}
                    checked={checked}
                    onChange={(next) => onChange(conditions.map((item, place) => (place === index ? next : item)))}
                    onRemove={() => onChange(conditions.filter((_, place) => place !== index))}
                />
            ))}
            {conditions.length < maxConditions && (
                <Button
                    variant="ghost"
                    size="sm"
                    icon={Plus}
                    className={styles.add}
                    onClick={() => onChange([...conditions, emptyCondition])}
                >
                    {t`Додати умову до етапу ${number}`}
                </Button>
            )}
        </div>
    );
}

/**
 * Props of {@link ConditionRow}.
 */
interface ConditionRowProps {
    /** The number of the condition on its stage. */
    readonly number: number;
    /** The condition. */
    readonly condition: StageConditionDto;
    /** What it is made of. */
    readonly choices: ConditionChoices;
    /** Whether to show what is wrong. */
    readonly checked: boolean;
    /** Called with the changed condition. */
    readonly onChange: (condition: StageConditionDto) => void;
    /** Called to take the condition away. */
    readonly onRemove: () => void;
}

/**
 * A condition: what it asks of, how that is compared and with what.
 * @param props The props.
 * @returns The row.
 */
function ConditionRow({ number, condition, choices, checked, onChange, onRemove }: ConditionRowProps) {
    const { t } = useLingui();
    const field = choices.fields.find(({ key }) => key === condition.field);
    const problem = checked ? conditionProblem(condition, choices.fields) : null;
    const message = problem ? t(problem.message) : undefined;

    /**
     * Asks of another field, compared in its usual way with nothing chosen yet.
     * @param key The field.
     */
    function chooseField(key: string): void {
        const next = choices.fields.find((item) => item.key === key);
        const operator = next && operatorsOf(next.kind)[0];
        if (next && operator) {
            onChange({ field: key, label: typeof next.label === "string" ? next.label : "", operator, values: [], names: [] });
        }
    }

    /**
     * Compares in another way; what was chosen stays as far as the new way takes it.
     * @param operator The operator.
     */
    function chooseOperator(operator: StageConditionOperator): void {
        const count = operator === "In" ? maxConditionValues : 1;
        onChange({ ...condition, operator, values: condition.values.slice(0, count), names: condition.names.slice(0, count) });
    }

    return (
        <div className={styles.condition} role="group" aria-label={t`Умова ${number}`}>
            <Field label={t`Від чого залежить етап`} error={problem?.part === "field" ? message : undefined}>
                {(ids) => (
                    <Select
                        {...ids}
                        value={condition.field}
                        placeholder={t`Оберіть поле`}
                        onChange={chooseField}
                        options={choices.fields.map(({ key, label }) => ({
                            value: key,
                            label: typeof label === "string" ? label : t(label),
                        }))}
                    />
                )}
            </Field>
            {field && (
                <Field label={t`Порівняння`}>
                    {(ids) => (
                        <Select
                            {...ids}
                            value={condition.operator}
                            onChange={(value) => chooseOperator(value as StageConditionOperator)}
                            options={operatorsOf(field.kind).map((operator) => ({ value: operator, label: t(operatorNames[operator]) }))}
                        />
                    )}
                </Field>
            )}
            {field?.kind === "Number" && (
                <Field label={t`Число`} error={problem?.part === "value" ? message : undefined}>
                    {(ids) => (
                        <TextInput
                            {...ids}
                            inputMode="decimal"
                            autoComplete="off"
                            maxLength={longestNumber}
                            value={condition.values[0] ?? ""}
                            onChange={(event) => onChange({ ...condition, values: event.target.value === "" ? [] : [event.target.value] })}
                        />
                    )}
                </Field>
            )}
            {field && field.kind !== "Number" && field.kind !== "Flag" && (
                <ConditionValues
                    condition={condition}
                    options={optionsOf(field, condition, choices)}
                    error={problem?.part === "value" ? message : undefined}
                    onChange={onChange}
                />
            )}
            <Button variant="ghost" size="sm" icon={X} className={styles.add} onClick={onRemove}>
                {t`Прибрати умову ${number}`}
            </Button>
        </div>
    );
}

/**
 * What a unit, a type or a choice may be compared with. A unit or a type the person is not offered stays in a condition that
 * names it already.
 * @param field What the condition asks of.
 * @param condition The condition.
 * @param choices The units and the types.
 * @returns The options.
 */
function optionsOf(field: ConditionField, condition: StageConditionDto, choices: ConditionChoices): SelectOption[] {
    if (field.kind === "Choice") {
        return field.options.map((option) => ({ value: option, label: option }));
    }

    const offered: SelectOption[] =
        field.kind === "Unit"
            ? choices.units.map(({ id, name, depth }) => ({ value: id, label: name, depth }))
            : choices.types
                  .filter(({ id, isActive }) => isActive || condition.values.includes(id))
                  .map(({ id, name }) => ({ value: id, label: name }));
    const kept = condition.values
        .map((value, index) => ({ value, label: condition.names[index] ?? value }))
        .filter(({ value }) => !offered.some((option) => option.value === value));
    return [...kept, ...offered];
}

/**
 * Props of {@link ConditionValues}.
 */
interface ConditionValuesProps {
    /** The condition. */
    readonly condition: StageConditionDto;
    /** What may be chosen. */
    readonly options: readonly SelectOption[];
    /** What is wrong with the choice. */
    readonly error: string | undefined;
    /** Called with the changed condition. */
    readonly onChange: (condition: StageConditionDto) => void;
}

/**
 * The value a condition compares with, or the list of them.
 * @param props The props.
 * @returns The choice, with the chosen ones under it when there may be several.
 */
function ConditionValues({ condition, options, error, onChange }: ConditionValuesProps) {
    const { t } = useLingui();
    const several = condition.operator === "In";
    const isNamed = condition.field.startsWith("$");

    /**
     * Compares with other values, whose names go along: units and types are kept by their identifiers.
     * @param values The values.
     */
    function choose(values: readonly string[]): void {
        const names = isNamed ? values.map((value) => options.find((option) => option.value === value)?.label ?? value) : [];
        onChange({ ...condition, values: [...values], names });
    }

    return (
        <>
            <Field label={several ? t`Додати значення` : t`Значення`} error={error}>
                {(ids) => (
                    <Select
                        {...ids}
                        value={several ? "" : (condition.values[0] ?? "")}
                        placeholder={t`Оберіть значення`}
                        disabled={several && condition.values.length >= maxConditionValues}
                        onChange={(value) => choose(several ? [...condition.values, value] : [value])}
                        options={several ? options.filter(({ value }) => !condition.values.includes(value)) : options}
                    />
                )}
            </Field>
            {several && condition.values.length > 0 && (
                <ul className={styles.values} aria-label={t`Обрані значення`}>
                    {condition.values.map((value) => {
                        const label = options.find((option) => option.value === value)?.label ?? value;
                        const name = insideQuotes(label);
                        return (
                            <li key={value}>
                                <Button
                                    variant="secondary"
                                    size="sm"
                                    iconEnd={X}
                                    aria-label={t`Прибрати значення «${name}»`}
                                    onClick={() => choose(condition.values.filter((item) => item !== value))}
                                >
                                    {label}
                                </Button>
                            </li>
                        );
                    })}
                </ul>
            )}
        </>
    );
}
