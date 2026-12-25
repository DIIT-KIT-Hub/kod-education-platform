/** The longest text the server reads as a code (matches InvitationCode.MaxLength). */
export const codeMaxLength = 128;

/**
 * The code a letter's button carries after `#`: a browser never sends that part of an address to a server.
 * @param hash The fragment of the address with its `#`.
 * @returns The code, or an empty text.
 */
export function codeOfFragment(hash: string): string {
    const text = hash.slice(1);
    try {
        return decodeURIComponent(text).trim().slice(0, codeMaxLength);
    } catch {
        // A percent sign that encodes nothing: the server decides what the text is worth.
        return text.slice(0, codeMaxLength);
    }
}
