/**
 * Tells whether the browser runs on an Apple device, whose shortcuts use ⌘ instead of Ctrl.
 * @returns Whether it does.
 */
export function isApple(): boolean {
    return /Macintosh|iPhone|iPad/u.test(navigator.userAgent);
}
