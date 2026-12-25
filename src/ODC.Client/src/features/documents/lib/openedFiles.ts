import { useSyncExternalStore } from "react";

/** The files opened since the page was loaded, by the person, the document and the digest of the file. */
const opened = new Set<string>();

/** Who is told of a file being opened. */
const listeners = new Set<() => void>();

/**
 * The key of a file: another person in this tab, or another version of the file, counts anew.
 * @param userId The person.
 * @param documentId The document.
 * @param sha256 The registered SHA-256 of the file.
 * @returns The key.
 */
function keyOf(userId: string, documentId: string, sha256: string): string {
    return `${userId}/${documentId}/${sha256}`;
}

/**
 * Remembers that a person opened or downloaded a file. It lives as long as the page does: it only guides the person to
 * the file before they confirm that they have read it, and proves nothing to the server.
 * @param userId The person.
 * @param documentId The document.
 * @param sha256 The registered SHA-256 of the file.
 */
export function markOpened(userId: string, documentId: string, sha256: string): void {
    opened.add(keyOf(userId, documentId, sha256));
    listeners.forEach((listener) => listener());
}

/**
 * Listens to files being opened.
 * @param listener Called after a change.
 * @returns Stops listening.
 */
function subscribe(listener: () => void): () => void {
    listeners.add(listener);
    return () => listeners.delete(listener);
}

/**
 * Whether a person opened a file since the page was loaded.
 * @param userId The person.
 * @param documentId The document.
 * @param sha256 The registered SHA-256 of the file.
 * @returns Whether they did.
 */
export function useOpened(userId: string, documentId: string, sha256: string): boolean {
    return useSyncExternalStore(subscribe, () => opened.has(keyOf(userId, documentId, sha256)));
}

/**
 * Forgets every opened file (between tests).
 */
export function forgetOpened(): void {
    opened.clear();
    listeners.forEach((listener) => listener());
}
