import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { maxDataBytes } from "@/shared/signing/formats";

/** The accepted document types (matches FileRules.DocumentTypes). */
export const accept = ".doc,.docx,.jpeg,.jpg,.odt,.ods,.pdf,.png,.ppt,.pptx,.rtf,.txt,.xls,.xlsx,.xml,.zip";

/**
 * What is wrong with a file chosen for a document (the server checks the same and more).
 * @param file The file.
 * @returns The message, or null.
 */
export function fileProblem(file: File): MessageDescriptor | null {
    const extension = file.name.slice(file.name.lastIndexOf(".")).toLowerCase();
    if (!accept.split(",").includes(extension)) {
        return msg`Цей тип файлу не підтримується. Оберіть PDF, документ Office, зображення або архів ZIP.`;
    }

    return file.size > maxDataBytes ? msg`Файл більший за 25 МБ. Оберіть менший.` : null;
}
