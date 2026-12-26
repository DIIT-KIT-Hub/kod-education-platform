import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import type { CaseEvidenceState, EvidenceDigest, EvidenceFailure, EvidenceProblem } from "@/shared/api/schema";
import type { BadgeTone } from "@/shared/ui/Badge";

/**
 * Where the evidence of a case stands.
 */
export const evidenceStateNames: Record<CaseEvidenceState, MessageDescriptor> = {
    None: msg`Немає`,
    Waiting: msg`Очікує на позначку часу`,
    Kept: msg`Чинне`,
    RenewalDue: msg`Час поновити`,
};

/**
 * The looks of the states.
 */
export const evidenceStateTones: Record<CaseEvidenceState, BadgeTone> = {
    None: "outline",
    Waiting: "outline",
    Kept: "success",
    RenewalDue: "warning",
};

/**
 * The digests as people write them.
 */
export const evidenceDigestNames: Record<EvidenceDigest, string> = {
    Sha256: "SHA-256",
    Sha384: "SHA-384",
    Sha512: "SHA-512",
};

/**
 * Why a case was not stamped the last time.
 */
export const evidenceFailureTexts: Record<EvidenceFailure, MessageDescriptor> = {
    AuthorityUnavailable: msg`Служба позначок часу не відповідає.`,
    AuthorityNotAllowed: msg`Кабінету не дозволено звертатися до цієї служби позначок часу. Повідомте адміністратора сервера.`,
    AuthorityRefused: msg`Служба позначок часу відхилила запит. Повідомте адміністратора сервера.`,
    StampInvalid: msg`Отримана позначка часу не пройшла перевірку, тому її не збережено.`,
    AuthorityUntrusted: msg`Служби позначок часу немає в Довірчому списку, тому її позначку не збережено.`,
    StatusUnknown: msg`Не вдалося перевірити, чи чинний сертифікат служби позначок часу.`,
    FileDamaged: msg`Файл або підпис документа справи пошкоджено. Подробиці є на сторінці «Тривале зберігання».`,
    ReceivedFileDamaged: msg`Отриманий файл імпортованого документа пошкоджено. Повідомте адміністратора сервера.`,
    RecordDamaged: msg`Запис свідчення пошкоджено. Повідомте адміністратора сервера.`,
};

/**
 * What a verification found wrong.
 */
export const evidenceProblemTexts: Record<EvidenceProblem, MessageDescriptor> = {
    FileMissing: msg`Один із файлів справи не знайдено у сховищі.`,
    FileChanged: msg`Один із файлів справи змінився після закриття справи або не читається.`,
    FilesDiffer: msg`Файли справи не збігаються з тими, які охоплює свідчення.`,
    RecordDamaged: msg`Запис свідчення пошкоджено.`,
    StampInvalid: msg`Одна з позначок часу недійсна.`,
    RenewedTooLate: msg`Свідчення не поновили, поки сертифікат служби позначок часу був чинний.`,
    AuthorityUntrusted: msg`Службі, яка видала позначку часу, не можна довіряти за Довірчим списком.`,
    StatusUnknown: msg`Файли й позначки часу цілі, але не вдалося дізнатися, чи чинний сертифікат служби. Спробуйте пізніше.`,
};
