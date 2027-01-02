import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import type {
    CapturedField,
    CapturedValueDto,
    CaptureDto,
    CaptureLevel,
    CaptureReason,
    ContractAmountOutcome,
    ContractPartyOutcome,
    DocumentFieldDefinitionDto,
    DocumentFieldMeaning,
    Requisite,
    RequisiteOutcome,
    TypeSuggestionDto,
} from "@/shared/api/schema";
import { isNumberText, longestText } from "@/shared/documents/documentFields";

/**
 * How much speaks for a proposal, in words: never a percentage.
 */
export const captureLevelNames: Record<CaptureLevel, MessageDescriptor> = {
    Reliable: msg({ message: "Надійно", context: "capture-level" }),
    Check: msg({ message: "Перевірте", context: "capture-level" }),
    Possible: msg({ message: "Можливо", context: "capture-level" }),
};

/**
 * Why a value is proposed. That it was recognized in a picture is told apart, beside the value.
 */
export const captureReasonTexts: Record<Exclude<CaptureReason, "Recognized">, MessageDescriptor> = {
    NextToTitle: msg`стоїть поруч із назвою документа`,
    NextToLabel: msg`стоїть поруч зі словом, яке його називає`,
    NextToDate: msg`поруч стоїть дата`,
    OnLineOfNumber: msg`стоїть в одному рядку з номером`,
    AtTop: msg`стоїть на початку документа`,
    CheckDigit: msg`контрольна цифра правильна`,
    InDirectory: msg`є в довіднику контрагентів`,
    SimilarName: msg`схожа назва є в довіднику`,
    NextToRole: msg`поруч названо сторону: постачальник, покупець чи подібне`,
    NextToTotal: msg`стоїть поруч зі словом «разом» чи подібним`,
    SumsUp: msg`сума без ПДВ і ПДВ разом дають це число`,
    MatchesWords: msg`збігається із сумою прописом`,
    DiffersFromWords: msg`прописом написано іншу суму`,
    SeveralFound: msg`знайдено кілька однаково ймовірних значень`,
    InRegister: msg`документ із таким номером і датою є в кабінеті`,
    AfterLegalForm: msg`стоїть після форми власності: ТОВ, АТ чи подібної`,
};

/** The mark of a value read from a picture. */
export const recognizedNote = msg`Зі скана — можливі помилки`;

/**
 * The reasons of a value in words, those that ask to look closer first.
 * @param reasons The codes.
 * @returns The texts; the recognition is left out ({@link recognizedNote}).
 */
export function reasonTexts(reasons: readonly CaptureReason[]): MessageDescriptor[] {
    const known = reasons.filter((reason) => reason !== "Recognized");
    return [...known.filter(isCautious), ...known.filter((reason) => !isCautious(reason))].map((reason) => captureReasonTexts[reason]);
}

/**
 * Whether a reason speaks for a closer look rather than for the value.
 * @param reason The reason.
 * @returns The answer.
 */
function isCautious(reason: CaptureReason): boolean {
    return reason === "DiffersFromWords" || reason === "SeveralFound";
}

/**
 * Whether a value was read from a picture, whose words may hold mistakes.
 * @param capture The reading.
 * @param value The value.
 * @returns The answer.
 */
export function isRecognized(capture: CaptureDto, value: CapturedValueDto): boolean {
    return capture.source === "Recognized" || value.reasons.includes("Recognized");
}

/**
 * Whether a file gave anything for a form (no form asks for a bank account).
 * @param capture The reading.
 * @returns The answer.
 */
export function foundAnything(capture: CaptureDto): boolean {
    return capture.types.length > 0 || capture.values.some((value) => value.field !== "Iban");
}

/**
 * What a field of the form takes from a file.
 */
export interface CaptureSlot {
    /** What the field holds now. */
    readonly current: string;
    /** Turns a value into what the field holds; null for one the field cannot take. */
    readonly textOf?: ((value: CapturedValueDto) => string | null) | undefined;
}

/**
 * A value that may be taken into an empty field.
 */
export interface CaptureOffer {
    /** The value. */
    readonly value: CapturedValueDto;
    /** What the field gets. */
    readonly text: string;
}

/**
 * What stands under a field: values to take while it is empty, or what the file says otherwise; null for nothing.
 */
export type CaptureOutcome =
    | { readonly kind: "offer"; readonly offers: readonly CaptureOffer[] }
    | { readonly kind: "note"; readonly value: CapturedValueDto }
    | null;

/**
 * Decides what stands under a field. An empty field is offered the best value — or all of those that fit equally —; a filled
 * one is never changed: only a value the file has and the field does not is told.
 * @param values The values found for the field, the best first.
 * @param slot The field.
 * @returns What to show.
 */
export function outcomeOf(values: readonly CapturedValueDto[], { current, textOf = plainText }: CaptureSlot): CaptureOutcome {
    const best = values[0];
    if (!best) {
        return null;
    }

    if (current.trim() !== "") {
        return values.some((value) => isSame(value, textOf(value) ?? value.value, current)) ? null : { kind: "note", value: best };
    }

    const equal = best.reasons.includes("SeveralFound") ? values.filter((value) => value.reasons.includes("SeveralFound")) : [best];
    const offers = equal.flatMap((value) => {
        const text = textOf(value);
        return text === null ? [] : [{ value, text }];
    });
    return offers.length > 0 ? { kind: "offer", offers } : { kind: "note", value: best };
}

/**
 * The value as it is.
 * @param value The value.
 * @returns Its text.
 */
function plainText(value: CapturedValueDto): string {
    return value.value;
}

/**
 * Whether a field already holds a value: the case, the spaces and the way an amount is written make no difference.
 * @param value The value.
 * @param text What the field would get.
 * @param current What it holds.
 * @returns The answer.
 */
function isSame(value: CapturedValueDto, text: string, current: string): boolean {
    if (value.field === "Amount") {
        return amountOf(text) === amountOf(current);
    }

    return comparable(text) === comparable(current);
}

/**
 * An amount without the spaces and with a point.
 * @param text The amount as typed.
 * @returns The number (NaN for no number).
 */
function amountOf(text: string): number {
    return Number(text.replace(/\s/gu, "").replace(",", "."));
}

/**
 * Makes a text comparable.
 * @param text The text.
 * @returns It in lower case with single spaces.
 */
function comparable(text: string): string {
    return text.trim().replace(/\s+/gu, " ").toLocaleLowerCase("uk");
}

/**
 * The values found for a field of the document.
 * @param capture The reading, or null while there is none.
 * @param field What the field means.
 * @returns The values, the best first.
 */
export function valuesOf(capture: CaptureDto | null, field: CapturedField): readonly CapturedValueDto[] {
    return capture?.values.filter((value) => value.field === field) ?? [];
}

/**
 * An amount as people type it here: with a comma.
 * @param value The amount.
 * @returns The text.
 */
export function amountText(value: CapturedValueDto): string {
    return value.value.replace(".", ",");
}

/**
 * Lets a text into a field only when it is not too long: a shortened number would be another one.
 * @param most The most characters of the field.
 * @returns What {@link CaptureSlot.textOf} needs.
 */
export function within(most: number): (value: CapturedValueDto) => string | null {
    return (value) => (value.value.length <= most ? value.value : null);
}

/** What an organization may call a currency among the options of a choice, by the code. */
const currencyWords: Readonly<Record<string, readonly string[]>> = {
    UAH: ["uah", "грн", "грн.", "гривня", "гривні", "₴"],
    USD: ["usd", "дол. сша", "долар сша", "долари сша", "$"],
    EUR: ["eur", "євро", "€"],
};

/**
 * What an own field of a type gets from a value.
 * @param field The field.
 * @param value The value.
 * @returns The text, or null when the field cannot take it.
 */
export function ownFieldText(field: DocumentFieldDefinitionDto, value: CapturedValueDto): string | null {
    switch (field.kind) {
        case "Number": {
            const text = amountText(value);
            return isNumberText(text) ? text : null;
        }
        case "Date":
            return /^\d{4}-\d{2}-\d{2}$/u.test(value.value) ? value.value : null;
        case "Choice": {
            const words = Object.hasOwn(currencyWords, value.value) ? (currencyWords[value.value] ?? []) : [comparable(value.value)];
            return field.options.find((option) => words.includes(comparable(option))) ?? null;
        }
        case "Text":
            return value.value.length <= (field.maxLength ?? longestText.Text ?? 0) ? value.value : null;
        default:
            return null;
    }
}

/**
 * What stands under the type of a document.
 */
export type TypeOutcome =
    | { readonly kind: "offer" | "tie"; readonly types: readonly TypeSuggestionDto[] }
    | { readonly kind: "note"; readonly types: readonly TypeSuggestionDto[] }
    | null;

/**
 * Decides what stands under the choice of the type: one type to take, a tie of equally likely ones, or — once the person
 * chose a type — only what the file looks like otherwise.
 * @param suggestions The types the file looks like.
 * @param offered The types the form offers.
 * @param current The type of the form, "" for none.
 * @param isChosen Whether a person chose it; a new document begins with a type nobody chose.
 * @returns What to show.
 */
export function typeOutcomeOf(
    suggestions: readonly TypeSuggestionDto[],
    offered: ReadonlySet<string>,
    current: string,
    isChosen: boolean,
): TypeOutcome {
    const types = suggestions.filter((type) => offered.has(type.typeId));
    if (types.length === 0) {
        return null;
    }

    const has = types.some((type) => type.typeId === current);
    if (isChosen && current !== "") {
        return has ? null : { kind: "note", types };
    }

    if (types.length > 1) {
        return { kind: "tie", types };
    }

    return has ? null : { kind: "offer", types };
}

/**
 * The meanings a field of a type may have, by its kind (matches the server).
 */
export const meaningsOfKind: Partial<Record<DocumentFieldDefinitionDto["kind"], readonly DocumentFieldMeaning[]>> = {
    Text: ["Number", "Currency"],
    Date: ["Date"],
    Number: ["Amount"],
    Choice: ["Currency"],
};

/**
 * What a field of a type means to the reading of a file.
 */
export const fieldMeaningNames: Record<DocumentFieldMeaning, MessageDescriptor> = {
    Number: msg({ message: "Номер", context: "field-meaning" }),
    Date: msg({ message: "Дата", context: "field-meaning" }),
    Amount: msg({ message: "Сума", context: "field-meaning" }),
    Currency: msg({ message: "Валюта", context: "field-meaning" }),
};

/**
 * The requisites looked for in the text of a file.
 */
export const requisiteNames: Record<Requisite, MessageDescriptor> = {
    Title: msg({ message: "Назва документа", context: "requisite" }),
    Number: msg({ message: "Номер", context: "requisite" }),
    Date: msg({ message: "Дата", context: "requisite" }),
    Company: msg({ message: "Назва підприємства", context: "requisite" }),
    BothParties: msg({ message: "Обидві сторони", context: "requisite" }),
    Supplier: msg({ message: "Постачальник", context: "requisite" }),
    Iban: msg({ message: "Рахунок IBAN", context: "requisite" }),
    Amount: msg({ message: "Сума", context: "requisite" }),
    AmountOrQuantity: msg({ message: "Сума або кількість", context: "requisite" }),
    Operation: msg({ message: "Зміст операції", context: "requisite" }),
    Term: msg({ message: "Строк дії", context: "requisite" }),
    Heading: msg({ message: "Заголовок до тексту", context: "requisite" }),
    Addressee: msg({ message: "Адресат", context: "requisite" }),
    SignerPosition: msg({ message: "Посада підписанта", context: "requisite" }),
    SignerName: msg({ message: "Прізвище та ім'я підписанта", context: "requisite" }),
};

/**
 * What came of looking for a requisite. A word that was not found says nothing about the document itself.
 */
export const requisiteOutcomeNames: Record<RequisiteOutcome, MessageDescriptor> = {
    Found: msg({ message: "знайдено", context: "requisite" }),
    NotFoundInText: msg({ message: "не знайдено в тексті", context: "requisite" }),
    NotChecked: msg({ message: "не перевірялось", context: "requisite" }),
};

/**
 * Why the amount of a document was not compared with its contract; the outcomes with numbers have sentences of their own.
 */
export const uncomparedAmountTexts: Record<Exclude<ContractAmountOutcome, "Within" | "Exceeds">, MessageDescriptor> = {
    TermsUnavailable: msg`Суму не порівняно: сума договору Вам недоступна або її не вказано.`,
    NoAmount: msg`Суму не порівняно: у картці документа немає суми.`,
    CurrencyUnknown: msg`Суму не порівняно: у картці документа не вказано валюту.`,
    CurrencyDiffers: msg`Суму не порівняно: валюта документа й договору різна.`,
    TaxUnknown: msg`Сума більша за суму договору, але різницею може бути ПДВ: порівняйте самі.`,
};

/**
 * Whether the contract names the counterparty of the document; nothing is told when it cannot be known.
 */
export const contractPartyTexts: Record<Exclude<ContractPartyOutcome, "Unknown">, MessageDescriptor> = {
    Named: msg`Контрагент документа є стороною договору.`,
    NotNamed: msg`Контрагента документа серед сторін договору не вказано.`,
};
