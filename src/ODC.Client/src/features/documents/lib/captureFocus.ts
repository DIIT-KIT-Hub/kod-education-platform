/**
 * Gives the focus to the control a proposal stands under: the button that was pressed is about to go.
 * @param proposal The proposal; its control is the first one before it in the same field.
 */
export function focusControlOf(proposal: HTMLElement | null): void {
    const field = proposal?.parentElement;
    requestAnimationFrame(() => field?.querySelector<HTMLElement>("input, textarea, button")?.focus());
}
