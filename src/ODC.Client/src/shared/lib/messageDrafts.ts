import { organizationBase } from "@/shared/api/organization";

/**
 * The messages people began and did not send, as the editor's HTML. They live in the memory of the page only: nothing
 * of a conversation is written to the browser's storage, so a reload or the end of the sign-in takes them away.
 */
const drafts = new Map<string, string>();

/**
 * The key of a draft: the person comes first, so the next one who signs in in this tab never gets another's text, and
 * the page's organization keeps chats of two databases apart.
 * @param userId The person who writes.
 * @param chatId The chat.
 * @returns The key.
 */
function keyOf(userId: string, chatId: string): string {
    return `${userId}|${organizationBase}|${chatId}`;
}

/**
 * The message a person began in a chat and did not send.
 * @param userId The person who writes.
 * @param chatId The chat.
 * @returns The HTML of the editor (empty when there is none).
 */
export function draftOf(userId: string, chatId: string): string {
    return drafts.get(keyOf(userId, chatId)) ?? "";
}

/**
 * Keeps the message a person is writing in a chat, in place of what was kept before.
 * @param userId The person who writes.
 * @param chatId The chat.
 * @param html The HTML of the editor; an empty text (the message was sent or erased) forgets the draft.
 */
export function keepDraft(userId: string, chatId: string, html: string): void {
    if (html) {
        drafts.set(keyOf(userId, chatId), html);
    } else {
        drafts.delete(keyOf(userId, chatId));
    }
}

/**
 * Forgets every draft (the sign-in ended).
 */
export function forgetDrafts(): void {
    drafts.clear();
}
