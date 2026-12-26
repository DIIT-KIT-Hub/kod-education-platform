import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { maxDataBytes } from "@/shared/signing/formats";
import { maxAnnexes, maxAnnexTitle } from "@/features/documents/api/annexesApi";

/**
 * An annex chosen for a document that is not saved yet.
 */
export interface StagedAnnex {
    /** Tells it from the others while the form is open. */
    readonly key: string;
    /** The title, the name of the file until the author gives another. */
    readonly title: string;
    /** The file. */
    readonly file: File;
}

/**
 * The first title of an annex: the name of its file without the extension.
 * @param fileName The name of the file.
 * @returns The title.
 */
export function titleOfFile(fileName: string): string {
    const dot = fileName.lastIndexOf(".");
    return (dot > 0 ? fileName.slice(0, dot) : fileName).trim().slice(0, maxAnnexTitle);
}

/**
 * The chosen files that may become annexes.
 */
export interface FittingFiles {
    /** The files to add. */
    readonly files: readonly File[];
    /** Why the others were left out, or null when none was. */
    readonly problem: MessageDescriptor | null;
}

/**
 * Leaves out the files that cannot be annexes: of another type, too large, or more than the document may have.
 * @param files The chosen files.
 * @param accept The accepted extensions, separated by commas.
 * @param count How many annexes the document has already.
 * @returns The files that fit and the first reason for the others.
 */
export function fittingFiles(files: readonly File[], accept: string, count: number): FittingFiles {
    const most = maxAnnexes;
    const extensions = accept.split(",");
    const known = files.filter((file) => extensions.includes(file.name.slice(file.name.lastIndexOf(".")).toLowerCase()));
    const small = known.filter((file) => file.size <= maxDataBytes);
    const fitting = small.slice(0, Math.max(0, most - count));
    let problem: MessageDescriptor | null = null;
    if (known.length < files.length) {
        problem = msg`Цей тип файлу не підтримується. Оберіть PDF, документ Office, зображення або архів ZIP.`;
    } else if (small.length < known.length) {
        problem = msg`Файл більший за 25 МБ. Оберіть менший.`;
    } else if (fitting.length < small.length) {
        problem = msg`Документ може мати не більше ${most} додатків.`;
    }

    return { files: fitting, problem };
}

/**
 * Moves an item one place up or down.
 * @param items The items.
 * @param index Where it stands.
 * @param by -1 for up, 1 for down.
 * @returns The items in the new order; the same order when there is no place to move to.
 */
export function moved<T>(items: readonly T[], index: number, by: -1 | 1): readonly T[] {
    const item = items[index];
    const place = index + by;
    if (item === undefined || place < 0 || place >= items.length) {
        return items;
    }

    const rest = items.filter((_, other) => other !== index);
    return [...rest.slice(0, place), item, ...rest.slice(place)];
}
