/**
 * What a person types into: everything else that takes the focus shows it by the browser's own rule (`:focus-visible`).
 */
const textField =
    'textarea, [contenteditable="true"], input:not([type="checkbox"], [type="radio"], [type="button"], [type="submit"], [type="reset"], [type="file"], [type="range"], [type="color"])';

/**
 * The attribute of a field that got the focus by itself; the styles of the fields read it.
 */
export const quietFocusAttribute = "data-quiet-focus";

/**
 * Whether a press was meant for a field: on the field, its label, or the shell that holds it with its buttons.
 * @param pressed What was pressed.
 * @param field The field.
 * @returns The answer.
 */
function belongsTo(pressed: Element, field: Element): boolean {
    const control = pressed.closest("button") ?? pressed;
    return (
        field.contains(pressed) ||
        pressed.contains(field) ||
        control.parentElement?.contains(field) === true ||
        pressed.closest("label")?.control === field
    );
}

/**
 * Keeps the frame off a field that takes the focus by itself (the first field of a page, the code of the authenticator, the
 * field of a form that has just opened): the caret alone says that one may type. The browser matches `:focus-visible` on
 * every focused text field, so the styles cannot tell the two apart. The frame comes with the first key or press in the
 * field, and at once for a field the person went to with the Tab key or the pointer.
 * @param root The document.
 * @returns Stops it (for the tests).
 */
export function watchQuietFocus(root: Document = document): () => void {
    let byTab = false;
    let pressed: Element | null = null;
    // The field that keeps the focus while the person is in another window: coming back to it changes nothing.
    let left: Element | null = null;
    const listening = new AbortController();
    const options = { capture: true, signal: listening.signal };

    /**
     * Shows the frame of the focused field again: the person works in it.
     */
    function show(): void {
        root.activeElement?.removeAttribute(quietFocusAttribute);
    }

    root.addEventListener(
        "keydown",
        (event) => {
            byTab = event.key === "Tab";
            pressed = null;
            show();
        },
        options,
    );
    root.addEventListener(
        "pointerdown",
        (event) => {
            byTab = false;
            pressed = event.target instanceof Element ? event.target : null;
            if (pressed && root.activeElement && belongsTo(pressed, root.activeElement)) {
                show();
            }
        },
        options,
    );
    root.addEventListener("input", show, options);
    root.addEventListener(
        "focusin",
        (event) => {
            const field = event.target;
            const returned = field === left;
            left = null;
            if (returned || !(field instanceof Element) || !field.matches(textField)) {
                return;
            }

            if (!byTab && !(pressed && belongsTo(pressed, field))) {
                field.setAttribute(quietFocusAttribute, "");
            }
        },
        options,
    );
    root.addEventListener(
        "focusout",
        (event) => {
            if (!(event.target instanceof Element)) {
                return;
            }

            if (root.hasFocus()) {
                event.target.removeAttribute(quietFocusAttribute);
            } else {
                left = event.target;
            }
        },
        options,
    );
    return () => listening.abort();
}
