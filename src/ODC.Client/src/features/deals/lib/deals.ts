import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import type { DealOfferState, DealRoomDocumentDto, DealRoomState } from "@/shared/api/schema";
import type { BadgeTone } from "@/shared/ui/Badge";

/** The longest name of a deal (matches DealRoom.NameMaxLength). */
export const maxDealName = 120;

/** The longest description of a deal (matches DealRoom.DescriptionMaxLength). */
export const maxDealDescription = 2000;

/** The most counterparties of a deal (the server allows no more). */
export const maxDealCounterparties = 10;

/** The most people of a deal (the server allows no more). */
export const maxDealMembers = 50;

/** The longest reason of a refusal of a file. */
export const maxDeclineReason = 1000;

/** The longest title of a document made of a file. */
export const maxDocumentTitle = 300;

/** The states a deal goes through. */
export const dealStates: readonly DealRoomState[] = ["Open", "Closed", "Archived"];

/** The looks of the states. */
export const dealStateTones: Record<DealRoomState, BadgeTone> = { Open: "success", Closed: "outline", Archived: "neutral" };

/** The looks of the states of an offered file. */
export const offerStateTones: Record<DealOfferState, BadgeTone> = { Pending: "warning", Accepted: "success", Declined: "danger" };

/** The sections of a deal, as its address names them. */
export const dealTabs = ["documents", "discussion", "members", "timeline"] as const;

/** A section of a deal. */
export type DealTab = (typeof dealTabs)[number];

/**
 * The section an address asks for. The discussion is only of whoever is in the deal.
 * @param value What the address says.
 * @param hasChat Whether the person has the chat of the deal.
 * @returns The section; the documents for anything else.
 */
export function dealTabOf(value: string | null, hasChat: boolean): DealTab {
    const tab = dealTabs.find((item) => item === value) ?? "documents";
    return tab === "discussion" && !hasChat ? "documents" : tab;
}

/** The types of files that may be offered (the server checks the content too). */
const offerExtensions = [
    ".pdf",
    ".doc",
    ".docx",
    ".xls",
    ".xlsx",
    ".ppt",
    ".pptx",
    ".odt",
    ".ods",
    ".rtf",
    ".txt",
    ".xml",
    ".jpg",
    ".jpeg",
    ".png",
    ".zip",
];

/** The value of the accept attribute for an offered file. */
export const offerAccept = offerExtensions.join(",");

/** The largest offered file: 25 MB. */
export const maxOfferSize = 25 * 1024 * 1024;

/**
 * Why a file cannot be offered, as far as the browser can tell.
 * @param file The file.
 * @returns The reason, or null.
 */
export function offerProblem(file: File): MessageDescriptor | null {
    const extension = file.name.slice(file.name.lastIndexOf(".")).toLowerCase();
    if (!offerExtensions.includes(extension)) {
        return msg`Цей тип файлу не підтримується. Оберіть PDF, документ Office, зображення або архів ZIP.`;
    }

    if (file.size === 0) {
        return msg`Файл порожній. Оберіть інший.`;
    }

    return file.size > maxOfferSize ? msg`Файл більший за 25 МБ. Оберіть менший.` : null;
}

/**
 * The title of a document made of a file: its name without the extension.
 * @param fileName The name of the file.
 * @returns The title.
 */
export function titleOfOffer(fileName: string): string {
    const dot = fileName.lastIndexOf(".");
    return (dot > 0 ? fileName.slice(0, dot) : fileName).trim().slice(0, maxDocumentTitle);
}

/**
 * The place a document takes when it is moved by one among those the person sees: hidden documents may stand between them.
 * @param documents The documents in the order of the deal.
 * @param documentId The moved document.
 * @param step -1 to move it up, 1 to move it down.
 * @returns The place, or null at the end of the list.
 */
export function placeAfterMove(documents: readonly DealRoomDocumentDto[], documentId: string, step: -1 | 1): number | null {
    const index = documents.findIndex((item) => item.documentId === documentId);
    return index < 0 ? null : (documents[index + step]?.position ?? null);
}
