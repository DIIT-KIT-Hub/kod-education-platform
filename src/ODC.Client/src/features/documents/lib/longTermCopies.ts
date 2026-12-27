import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import type { DocumentLongTermCopiesDto, LongTermCopyAbsence, LongTermCopyFailure } from "@/shared/api/schema";

/**
 * Why a document has no long-term copy. Nothing is shown while the service is off, its text only completes the list.
 */
export const copyAbsenceTexts: Record<LongTermCopyAbsence, MessageDescriptor> = {
    Off: msg`Довгострокові копії в кабінеті не ввімкнено.`,
    NotSigned: msg`У документа немає підписів, які перевірив сервер, тому копії для нього не створюють.`,
    Imported: msg`Документ підписали поза кабінетом. Копій для таких документів кабінет не створює.`,
    FormatNotSupported: msg`Для цього формату підпису кабінет копій не створює.`,
    CaseNotClosed: msg`Копію буде створено після того, як документ покладуть до справи, а справу закриють.`,
    CaseInDestruction: msg`Справу внесено до акта про знищення, тому копію не створюють.`,
    RetentionUndecided: msg`Для справи ще не визначено, до якого часу її зберігати. Копію буде створено після цього.`,
    Pending: msg`Кабінет створить копію сам. Вам нічого робити не потрібно.`,
};

/**
 * Why a copy was not made or not prolonged the last time.
 */
export const copyFailureTexts: Record<LongTermCopyFailure, MessageDescriptor> = {
    AuthorityUnavailable: msg`Служба позначок часу не відповідає. Кабінет спробує ще раз.`,
    AuthorityNotAllowed: msg`Кабінету не дозволено звертатися до цієї служби позначок часу. Повідомте адміністратора сервера.`,
    AuthorityRefused: msg`Служба позначок часу відхилила запит. Повідомте адміністратора сервера.`,
    StampInvalid: msg`Отримана позначка часу не пройшла перевірку, тому її не збережено.`,
    AuthorityUntrusted: msg`Служби позначок часу або надавача сертифіката немає в Довірчому списку, тому копію не збережено.`,
    StatusUnknown: msg`Не вдалося дізнатися, чи чинні сертифікати підпису. Кабінет спробує ще раз.`,
    CertificateRevoked: msg`Один із сертифікатів підпису або позначки часу скасовано, тому копію не продовжено. Повідомте адміністратора сервера.`,
    DataMissing: msg`У підписі бракує даних для перевірки, а отримати їх кабінет не може.`,
    Lapsed: msg`Строк останньої позначки минув, продовжити копію вже не можна. Оригінал збережено без змін.`,
    OriginalDamaged: msg`Оригінал пошкоджено або його немає у сховищі. Повідомте адміністратора сервера.`,
    Unreadable: msg`Будова файлу з підписом не дає змоги додати до копії позначку часу.`,
    Encrypted: msg`PDF зашифровано, тому додати до копії позначку часу не можна.`,
    TooLarge: msg`Файл завеликий: налаштування кабінету не дають змоги створити копію.`,
    LimitReached: msg`Файлу потрібно більше позначок часу, ніж дозволено. Повідомте адміністратора сервера.`,
    CheckFailed: msg`Нова копія не пройшла перевірку сервера, тому її не збережено.`,
    NotNeeded: msg`Підписи можна перевірити й без копії протягом усього строку зберігання справи.`,
};

/**
 * Tells whether the card says anything of the copies: not while the service is off, nor to whom the server tells nothing (a
 * guest without a copy, a reader who does not see the case).
 * @param copies What the server answered, if it did.
 * @returns Whether there is something to show.
 */
export function showsCopies(copies: DocumentLongTermCopiesDto | undefined): copies is DocumentLongTermCopiesDto {
    return copies !== undefined && (copies.copies.length > 0 || (copies.absence !== null && copies.absence !== "Off"));
}
