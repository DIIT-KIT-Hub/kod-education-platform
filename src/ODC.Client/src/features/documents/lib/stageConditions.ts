import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import type {
    DocumentFieldDefinitionDto,
    DocumentTypeOptionDto,
    SkipReasonDto,
    StageConditionDto,
    StageConditionOperator,
    UnitOptionDto,
} from "@/shared/api/schema";
import { formatNumber, formattingLocale } from "@/shared/i18n/format";
import { isNumberText, valueOf, type FieldValues } from "@/shared/documents/documentFields";
import { conditionsOf, type RouteStage, type RouteStages } from "./route";

/** The most conditions of a stage (matches StageConditions.MaxPerStage). */
export const maxConditions = 3;

/** The most values a condition lists (matches StageConditions.MaxValues). */
export const maxConditionValues = 50;

/** The unit of the document, in a condition (matches StageConditions.UnitField). */
export const unitField = "$unit";

/** The type of the document, in a condition (matches StageConditions.TypeField). */
export const typeField = "$type";

/** The amount of the contract in hryvnias, in a condition (matches StageConditions.AmountField). */
export const amountField = "$amount";

/** What the built-in fields are called. */
const builtInNames: Readonly<Record<string, MessageDescriptor>> = {
    [unitField]: msg({ message: "Підрозділ", context: "stage-condition" }),
    [typeField]: msg({ message: "Вид документа", context: "stage-condition" }),
    [amountField]: msg({ message: "Сума договору", context: "stage-condition" }),
};

/**
 * What a condition may ask of: how it is compared and what it may be compared with.
 */
export interface ConditionField {
    /** The key: a built-in one or that of an own field of the type. */
    readonly key: string;
    /** What it is called. */
    readonly label: MessageDescriptor | string;
    /** What it holds. */
    readonly kind: "Number" | "Choice" | "Flag" | "Unit" | "Type";
    /** The values of a choice. */
    readonly options: readonly string[];
}

/** Translates a name. */
type Translate = (name: MessageDescriptor) => string;

/**
 * What the conditions of a route written for a type may ask of (the server checks the same).
 * @param type The type, or undefined for a route for any.
 * @returns The fields: texts and days are not compared.
 */
export function conditionFields(type: DocumentTypeOptionDto | undefined): ConditionField[] {
    const fields: ConditionField[] = [
        { key: unitField, label: builtInNames[unitField] ?? "", kind: "Unit", options: [] },
        { key: typeField, label: builtInNames[typeField] ?? "", kind: "Type", options: [] },
    ];
    if (type?.isContract) {
        fields.push({ key: amountField, label: builtInNames[amountField] ?? "", kind: "Number", options: [] });
    }

    for (const { key, label, kind, options } of type?.fields ?? []) {
        if (kind === "Number" || kind === "Choice" || kind === "Flag") {
            fields.push({ key, label, kind, options });
        }
    }

    return fields;
}

/**
 * How a field is compared.
 * @param kind What it holds.
 * @returns The operators, the usual one first.
 */
export function operatorsOf(kind: ConditionField["kind"]): readonly StageConditionOperator[] {
    switch (kind) {
        case "Number":
            return ["GreaterThan", "GreaterOrEqual", "LessThan", "Equal", "NotEqual"];
        case "Flag":
            return ["IsTrue", "IsFalse"];
        default:
            return ["Equal", "NotEqual", "In"];
    }
}

/** The names of the operators in the choice of one. */
export const operatorNames: Record<StageConditionOperator, MessageDescriptor> = {
    GreaterThan: msg({ message: "більше ніж", context: "stage-condition" }),
    GreaterOrEqual: msg({ message: "не менше ніж", context: "stage-condition" }),
    LessThan: msg({ message: "менше ніж", context: "stage-condition" }),
    Equal: msg({ message: "дорівнює", context: "stage-condition" }),
    NotEqual: msg({ message: "не дорівнює", context: "stage-condition" }),
    In: msg({ message: "одне з", context: "stage-condition" }),
    IsTrue: msg({ message: "позначено", context: "stage-condition" }),
    IsFalse: msg({ message: "не позначено", context: "stage-condition" }),
};

/** A condition that was just added: nothing is chosen in it yet. */
export const emptyCondition: StageConditionDto = { field: "", label: "", operator: "Equal", values: [], names: [] };

/**
 * What is wrong with a condition of a base route (the server checks the same).
 * @param condition The condition.
 * @param fields What the conditions of the route may ask of.
 * @returns The part to correct and the message, or null.
 */
export function conditionProblem(
    condition: StageConditionDto,
    fields: readonly ConditionField[],
): { readonly part: "field" | "value"; readonly message: MessageDescriptor } | null {
    if (condition.field === "") {
        return { part: "field", message: msg`Оберіть, від чого залежить етап.` };
    }

    const field = fields.find(({ key }) => key === condition.field);
    if (!field) {
        return { part: "field", message: msg`Цього поля немає в обраному виді документів. Оберіть інше.` };
    }

    if (field.kind === "Flag") {
        return null;
    }

    const value = condition.values[0]?.trim() ?? "";
    if (field.kind === "Number") {
        return isNumberText(value) ? null : { part: "value", message: msg`Вкажіть число, наприклад 1250,50.` };
    }

    const isGone = field.kind === "Choice" && condition.values.some((item) => !field.options.includes(item));
    return value === "" || isGone ? { part: "value", message: msg`Оберіть значення зі списку.` } : null;
}

/**
 * Whether every condition of a base route may be saved.
 * @param stages The stages.
 * @param fields What the conditions may ask of.
 * @returns The answer.
 */
export function conditionsAreRight(stages: RouteStages, fields: readonly ConditionField[]): boolean {
    return stages.every((stage) => conditionsOf(stage).every((condition) => conditionProblem(condition, fields) === null));
}

/**
 * The units a document belongs to.
 */
export interface UnitPath {
    /** The unit and those above it, as far as they are known here. */
    readonly ids: readonly string[];
    /** Whether all of them are known. */
    readonly isWhole: boolean;
}

/**
 * The path of a unit. An author is given only the units they write documents in, so the ones above may be missing.
 * @param units The units in the order of the tree.
 * @param unitId The unit of the document.
 * @returns The path.
 */
export function unitPathOf(units: readonly UnitOptionDto[], unitId: string): UnitPath {
    const place = units.findIndex(({ id }) => id === unitId);
    const ids: string[] = [];
    let depth = Number.POSITIVE_INFINITY;
    for (const unit of units.slice(0, place + 1).toReversed()) {
        if (unit.depth < depth) {
            ids.push(unit.id);
            depth = unit.depth;
        }
    }

    // Without the head of the organization nothing tells which of the units before it are really above this one.
    return depth === 0 ? { ids, isWhole: true } : { ids: place < 0 ? [] : [unitId], isWhole: false };
}

/**
 * What the form of a document says about it.
 */
export interface DocumentFacts {
    /** The type. */
    readonly typeId: string;
    /** The own fields of the type. */
    readonly fields: readonly DocumentFieldDefinitionDto[];
    /** Their values. */
    readonly values: FieldValues;
    /** The unit with those above it. */
    readonly unit: UnitPath;
    /** The amount of the contract in hryvnias; null for none, and for one in another currency. */
    readonly amount: number | null;
}

/** Whether a stage will be on the route; "unknown" is left to the server. */
export type StageOutlook = "included" | "skipped" | "unknown";

/**
 * Compares a number of a document with that of a condition.
 * @param operator The operator.
 * @param number The number of the document.
 * @param limit The number of the condition as it is kept.
 * @returns Whether the condition is met.
 */
function compares(operator: StageConditionOperator, number: number, limit: string | undefined): boolean {
    const other = toNumber(limit ?? "");
    switch (operator) {
        case "GreaterThan":
            return number > other;
        case "GreaterOrEqual":
            return number >= other;
        case "LessThan":
            return number < other;
        case "NotEqual":
            return number !== other;
        default:
            return number === other;
    }
}

/**
 * Reads a number written with a comma or a point.
 * @param text The text.
 * @returns The number.
 */
function toNumber(text: string): number {
    return Number(text.replace(",", "."));
}

/**
 * Judges a document by one condition, as the server will when it is sent.
 * @param condition The condition.
 * @param facts What the document says.
 * @returns Whether it is met, or null while that cannot be told.
 */
function judge({ field, operator, values }: StageConditionDto, facts: DocumentFacts): boolean | null {
    const wanted = operator !== "NotEqual";
    if (field === unitField) {
        const found = values.some((value) => facts.unit.ids.includes(value));
        return found || facts.unit.isWhole ? found === wanted : null;
    }

    if (field === typeField) {
        return values.includes(facts.typeId) === wanted;
    }

    if (field === amountField) {
        // An amount nobody knows yet keeps the stage on the route.
        return facts.amount === null || compares(operator, facts.amount, values[0]);
    }

    const definition = facts.fields.find(({ key }) => key === field);
    if (!definition) {
        return null;
    }

    const value = valueOf(definition, facts.values).trim();
    switch (definition.kind) {
        case "Flag":
            return (value === "true") === (operator === "IsTrue");
        case "Number":
            return isNumberText(value) ? compares(operator, toNumber(value), values[0]) : null;
        case "Choice":
            return value === "" ? null : values.includes(value) === wanted;
        default:
            return null;
    }
}

/**
 * Whether a stage will be on the route of a document.
 * @param conditions Its conditions: all of them must be met.
 * @param facts What the document says.
 * @returns The answer.
 */
export function outlookOf(conditions: readonly StageConditionDto[], facts: DocumentFacts): StageOutlook {
    const verdicts = conditions.map((condition) => judge(condition, facts));
    if (verdicts.includes(false)) {
        return "skipped";
    }

    return verdicts.includes(null) ? "unknown" : "included";
}

/**
 * The stages a document would be sent without.
 * @param stages The stages.
 * @param facts What the document says.
 * @returns The stages with their numbers.
 */
export function skippedOf(stages: RouteStages, facts: DocumentFacts): { readonly number: number; readonly stage: RouteStage }[] {
    return stages
        .map((stage, index) => ({ number: index + 1, stage }))
        .filter(({ stage }) => outlookOf(conditionsOf(stage), facts) === "skipped");
}

/**
 * What a condition asks of.
 * @param condition The condition.
 * @param translate Translates a name.
 * @returns The name of the field.
 */
function labelOf({ field, label }: StageConditionDto, translate: Translate): string {
    // An own key never begins with "$", yet it may be the name of something every object has.
    const builtIn = field.startsWith("$") ? builtInNames[field] : undefined;
    return builtIn ? translate(builtIn) : label;
}

/**
 * A value as people read it.
 * @param condition The condition it belongs to.
 * @param value The value.
 * @returns The value; a number with its digits grouped.
 */
function shownValue({ field, operator }: StageConditionDto, value: string): string {
    const isNumber = field === amountField || operator === "GreaterThan" || operator === "GreaterOrEqual" || operator === "LessThan";
    return isNumber && isNumberText(value) ? formatNumber(toNumber(value)) : value;
}

/**
 * The values of a condition as people read them.
 * @param condition The condition.
 * @returns The names of units and types, else the values.
 */
function shownValues(condition: StageConditionDto): string {
    const shown = condition.names.length > 0 ? condition.names : condition.values.map((value) => shownValue(condition, value));
    return shown.join(", ");
}

/**
 * A condition in words («Сума > 100 000»).
 * @param condition The condition.
 * @param translate Translates a name.
 * @returns The text.
 */
export function describeCondition(condition: StageConditionDto, translate: Translate): string {
    const label = labelOf(condition, translate);
    const values = shownValues(condition);
    switch (condition.operator) {
        case "GreaterThan":
            return `${label} > ${values}`;
        case "GreaterOrEqual":
            return `${label} ≥ ${values}`;
        case "LessThan":
            return `${label} < ${values}`;
        case "Equal":
            return `${label} = ${values}`;
        case "NotEqual":
            return `${label} ≠ ${values}`;
        case "In":
            return translate(msg`${label} — одне з: ${values}`);
        case "IsTrue":
            return translate(msg`«${label}» позначено`);
        default:
            return translate(msg`«${label}» не позначено`);
    }
}

/**
 * All conditions of a stage in words.
 * @param conditions The conditions.
 * @param translate Translates a name.
 * @returns The text.
 */
export function describeConditions(conditions: readonly StageConditionDto[], translate: Translate): string {
    return new Intl.ListFormat(formattingLocale(), { type: "conjunction" }).format(
        conditions.map((condition) => describeCondition(condition, translate)),
    );
}

/**
 * Why a stage was skipped («Сума 80 000 ≤ 100 000»): the condition was not met, so the sign is the opposite one.
 * @param reason The condition with the value the document had.
 * @param translate Translates a name.
 * @returns The text.
 */
export function describeSkip({ condition, seen }: SkipReasonDto, translate: Translate): string {
    const label = labelOf(condition, translate);
    const values = shownValues(condition);
    const had = shownValue(condition, seen);
    switch (condition.operator) {
        case "GreaterThan":
            return `${label} ${had} ≤ ${values}`;
        case "GreaterOrEqual":
            return `${label} ${had} < ${values}`;
        case "LessThan":
            return `${label} ${had} ≥ ${values}`;
        case "NotEqual":
            return `${label} ${had} = ${values}`;
        case "IsTrue":
            return translate(msg`«${label}» не позначено`);
        case "IsFalse":
            return translate(msg`«${label}» позначено`);
        default:
            return `${label} ${had} ≠ ${values}`;
    }
}
