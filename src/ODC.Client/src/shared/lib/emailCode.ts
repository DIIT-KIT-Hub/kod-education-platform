/**
 * White space, separators, dashes and invisible format characters of any script: what a code copied from an e-mail may
 * carry between or around its digits (a no-break, thin or zero-width space, an en dash; review R6-Y05).
 */
const IGNORED = /[\s\p{Z}\p{Pd}\p{Cf}]/gu;

/**
 * Reads a typed confirmation code the way the server reads it (`EmailConfirmations.Normalize`): without white space,
 * separators, dashes and format characters; whatever else it holds stays and fails the check.
 * @param typed The code as typed or pasted.
 * @returns The code to send.
 */
export function normalizeEmailCode(typed: string): string {
    return typed.replace(IGNORED, "");
}

/**
 * Whether a typed confirmation code is six digits once read.
 * @param typed The code as typed or pasted.
 * @returns `true` for six ASCII digits.
 */
export function isEmailCode(typed: string): boolean {
    return /^\d{6}$/.test(normalizeEmailCode(typed));
}
