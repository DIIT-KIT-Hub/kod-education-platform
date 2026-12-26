import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import type { DocumentTextStatus } from "@/shared/api/schema";

/** What is said of a file by the state of its text. */
const statusTexts: Record<DocumentTextStatus, MessageDescriptor> = {
    Pending: msg`Текст ще не проіндексовано`,
    Indexed: msg`Текст проіндексовано`,
    NoText: msg`Немає текстового шару`,
    Unsupported: msg`Не підтримується для цього формату`,
    Failed: msg`Не вдалося прочитати текст файлу`,
};

/**
 * Whether the text of a document's file can be searched, and why not.
 * @param props The props.
 * @param props.status The state of the text.
 * @param props.truncated Whether only the beginning of a long text is searched.
 * @returns The words.
 */
export function TextStatus({ status, truncated }: { readonly status: DocumentTextStatus; readonly truncated: boolean }) {
    const { t } = useLingui();
    return <>{status === "Indexed" && truncated ? t`Проіндексовано лише початок тексту` : t(statusTexts[status])}</>;
}
