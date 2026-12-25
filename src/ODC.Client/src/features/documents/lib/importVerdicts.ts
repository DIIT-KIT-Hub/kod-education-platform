import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import type { ImportReason, ImportTimeSource, ImportVerdict } from "@/shared/api/schema";
import type { BadgeTone } from "@/shared/ui/Badge";

/**
 * How the interface speaks of a verdict on a signature made outside the cabinet.
 */
export interface VerdictText {
    /** The look of the badge. */
    readonly tone: BadgeTone;
    /** The verdict in a few words. */
    readonly title: MessageDescriptor;
    /** What it means. */
    readonly text: MessageDescriptor;
}

/**
 * The verdicts. None of them says «Перевірено», the word of a signature made in the cabinet.
 */
export const verdictTexts: Record<ImportVerdict, VerdictText> = {
    Valid: {
        tone: "success",
        title: msg`Дійсний`,
        text: msg`Підпис відповідає файлу. Позначка часу доводить, що сертифікат тоді був чинний.`,
    },
    ValidNoTimeProof: {
        tone: "outline",
        title: msg`Дійсний, час не доведено`,
        text: msg`Підпис відповідає файлу, а сертифікат був чинний під час перевірки. Коли саме підписано, ніщо не доводить.`,
    },
    Indeterminate: {
        tone: "warning",
        title: msg`Підтверджено не все`,
        text: msg`Кабінет не може остаточно сказати, чи дійсний цей підпис.`,
    },
    Invalid: {
        tone: "danger",
        title: msg`Недійсний`,
        text: msg`Підпис не відповідає файлу або сертифікату.`,
    },
};

/**
 * Why a signature is not simply valid; nothing for one that is.
 */
export const reasonTexts: Record<ImportReason, MessageDescriptor | null> = {
    None: null,
    NotInForce: msg`Сертифікат не чинний, і ніщо не доводить, що підпис зроблено, поки він діяв.`,
    UnknownIssuer: msg`Видавця сертифіката немає в чинному Довірчому списку.`,
    Revoked: msg`Сертифікат відкликано. Чи був він відкликаний, коли підписували, кабінет не знає.`,
    StatusUnknown: msg`Надавач не повідомив, чи не відкликано сертифікат.`,
    NotConfirmed: msg`Сервер не зміг перевірити сам підпис: його створено за старим алгоритмом або сертифікат видав невідомий надавач.`,
    NotQualified: msg`Сертифікат не є кваліфікованим.`,
    NotForSigning: msg`Сертифікат видано не для підписів і печаток.`,
    ChangedLater: msg`Файл змінено після цього підпису. Підпис стосується лише попередньої версії файлу.`,
    DoesNotMatch: msg`Підпис не відповідає файлу або ключу сертифіката.`,
};

/**
 * What tells the time of a signature made outside the cabinet.
 */
export const importTimeSourceNames: Record<ImportTimeSource, MessageDescriptor> = {
    None: msg`У файлі немає часу підписання`,
    TimeStamp: msg`Позначка часу, перевірена сервером`,
    SignatureAttribute: msg`Час, який записала програма підписанта. Доказом він не є`,
};
