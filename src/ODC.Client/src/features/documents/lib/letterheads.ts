import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import type { DocumentFieldKind, DocumentTypeLetterheadDto, LetterheadDto, LetterheadKind, LetterheadLayout } from "@/shared/api/schema";

/** The address of the list of letterheads. */
export const letterheadsAddress = "/admin/document-types/letterheads";

/** The longest texts of a letterhead (match the constants of the server's Letterhead). */
export const letterheadLimits = { name: 150, long: 300, short: 150, unit: 200, kindName: 100, place: 100 } as const;

/** The kinds in the order of the choice. */
export const letterheadKinds = ["General", "Letter", "Specific"] as const satisfies readonly LetterheadKind[];

/** The layouts in the order of the choice. */
export const letterheadLayouts = ["Centered", "Cornered"] as const satisfies readonly LetterheadLayout[];

/** What the letterheads are for. */
export const letterheadKindNames: Record<LetterheadKind, MessageDescriptor> = {
    General: msg({ message: "Загальний", context: "letterhead-kind" }),
    Letter: msg({ message: "Для листів", context: "letterhead-kind" }),
    Specific: msg({ message: "Для одного виду документа", context: "letterhead-kind" }),
};

/** Where the details at the top stand. */
export const letterheadLayoutNames: Record<LetterheadLayout, MessageDescriptor> = {
    Centered: msg({ message: "По центру", context: "letterhead-layout" }),
    Cornered: msg({ message: "У лівому куті", context: "letterhead-layout" }),
};

/** The details of a type that are switched on and off. */
export type LetterheadSwitch = Exclude<keyof DocumentTypeLetterheadDto, "letterheadId" | "kindName" | "place">;

/**
 * A detail a document may have on its letterhead.
 */
export interface LetterheadSwitchInfo {
    /** The property of the type. */
    readonly key: LetterheadSwitch;
    /** Its name. */
    readonly label: MessageDescriptor;
    /** Where the cabinet takes it from. */
    readonly hint: MessageDescriptor;
    /** Whether only a letter prints it. */
    readonly onlyLetter: boolean;
}

/** The details in the order they stand on the page. */
export const letterheadSwitches: readonly LetterheadSwitchInfo[] = [
    {
        key: "hasRegistration",
        label: msg`Дата й реєстраційний індекс`,
        hint: msg`Доки документ не зареєстровано, на їхньому місці порожні лінії.`,
        onlyLetter: false,
    },
    {
        key: "hasReference",
        label: msg`Посилання на документ, на який відповідають`,
        hint: msg`Рядок «На № … від …». Кабінет бере дані зі зв'язку «Відповідь на».`,
        onlyLetter: true,
    },
    {
        key: "hasAddressee",
        label: msg`Адресат`,
        hint: msg`Контрагенти документа з їхніми адресами.`,
        onlyLetter: false,
    },
    { key: "hasHeading", label: msg`Заголовок до тексту`, hint: msg`Назва документа.`, onlyLetter: false },
    {
        key: "hasSignature",
        label: msg`Посади й імена підписантів`,
        hint: msg`Люди з маршруту, які підписують. Запрошених без облікового запису й адресатів за посадою тут немає.`,
        onlyLetter: false,
    },
    {
        key: "hasExecutor",
        label: msg({ message: "Виконавець", context: "letterhead" }),
        hint: msg`Прізвище та ім'я автора внизу листа.`,
        onlyLetter: true,
    },
];

/**
 * An own field a letterhead reads by its key: what the author types there is printed instead of what the cabinet finds.
 */
export interface LetterheadField {
    /** The key the server knows (its LetterheadTextReader). */
    readonly key: string;
    /** The name a new field gets; it may be changed. */
    readonly label: MessageDescriptor;
    /** The kind a new field gets. */
    readonly kind: DocumentFieldKind;
    /** Whether letters print it, the other documents, or both. */
    readonly printedOn: "letters" | "others" | "all";
}

/** The own fields a letterhead reads. */
const letterheadFields: readonly LetterheadField[] = [
    { key: "addressee", label: msg`Адресат`, kind: "Multiline", printedOn: "all" },
    { key: "place", label: msg`Місце складання`, kind: "Text", printedOn: "others" },
    { key: "reference_number", label: msg`Номер документа, на який відповідаємо`, kind: "Text", printedOn: "letters" },
    { key: "reference_date", label: msg`Дата документа, на який відповідаємо`, kind: "Date", printedOn: "letters" },
    { key: "executor_phone", label: msg`Телефон виконавця`, kind: "Text", printedOn: "letters" },
];

/**
 * The own fields a type may still get for its letterhead.
 * @param kind The kind of the letterhead.
 * @param keys The keys of the fields the type has.
 * @returns The fields it lacks.
 */
export function missingFieldsOf(kind: LetterheadKind, keys: ReadonlySet<string | null>): LetterheadField[] {
    const place = kind === "Letter" ? "letters" : "others";
    return letterheadFields.filter(({ key, printedOn }) => (printedOn === "all" || printedOn === place) && !keys.has(key));
}

/**
 * What a type begins with once a letterhead is chosen: the usual details of its kind. The texts typed before stay.
 * @param letterhead The chosen letterhead.
 * @param before What the type had.
 * @returns The choice of the type.
 */
export function chooseLetterhead(letterhead: LetterheadDto, before: DocumentTypeLetterheadDto | null): DocumentTypeLetterheadDto {
    const isLetter = letterhead.kind === "Letter";
    return {
        letterheadId: letterhead.id,
        kindName: before?.kindName ?? null,
        place: before?.place ?? null,
        hasRegistration: true,
        hasHeading: true,
        hasAddressee: isLetter,
        hasReference: isLetter,
        hasSignature: true,
        hasExecutor: isLetter,
    };
}
