import type { QueryClient } from "@tanstack/react-query";
import { identityOf, reloadAuthContext } from "@/shared/session/session";

/**
 * The address of the page that shows recovery codes made in the profile.
 */
export const newRecoveryCodesPath = "/profile/recovery-codes";

/**
 * The address the person comes from and goes back to.
 */
export const securityPath = "/profile/security";

/**
 * The codes on their way from the card that made them to the page that shows them. They live in the memory of this tab
 * alone: never in the query cache, the history entry or the browser's storage, where they would outlast the page.
 */
let kept: readonly string[] | null = null;

/**
 * Keeps recovery codes the server answered once for the page that shows them.
 * @param codes The codes.
 */
export function keepNewRecoveryCodes(codes: readonly string[]): void {
    kept = codes;
}

/**
 * The recovery codes kept for the page.
 * @returns The codes; null when there are none (the page was loaded again, or opened by its address).
 */
export function newRecoveryCodes(): readonly string[] | null {
    return kept;
}

/**
 * Forgets the kept codes: the page that showed them was left.
 */
export function forgetNewRecoveryCodes(): void {
    kept = null;
}

/**
 * Asks the server whether the browser still has the sign-in the page was opened with. The page of the codes holds the
 * tab, so somebody may have signed out or in in another tab meanwhile.
 * @param queryClient The query client.
 * @returns True when the same person is signed in; false for somebody else or nobody.
 * @throws When the server did not answer.
 */
export async function sameSignIn(queryClient: QueryClient): Promise<boolean> {
    const before = identityOf(queryClient);
    const context = await reloadAuthContext(queryClient);
    return typeof before === "string" && context.user?.id === before;
}
