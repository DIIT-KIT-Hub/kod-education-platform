import type { UserEvent } from "@testing-library/user-event";

/**
 * How long a click into an editor is given before anyone types. ProseMirror (prosemirror-view 1.43+) starts following the
 * browser's selection in a timer of 20 ms after the editor takes the focus (`focus` handler of its input) and reads
 * characters only while it follows it: a person types well after that, but `user-event` types in the same turn as the
 * click, so the first characters would be taken for changes of a document that is not being edited. Timers run in the
 * order they are due, so this one fires after ProseMirror's.
 */
const editorFocusDelay = 30;

/**
 * Tells whether an element is, or is inside, something the user can type into as rich text.
 * @param element The target of a user action.
 * @returns True for an editable region (a Tiptap editor).
 */
function isEditor(element: Element): boolean {
    return element.closest('[contenteditable="true"]') !== null;
}

/**
 * Waits as long as a person would between the click into an editor and the first key.
 * @returns A promise that settles after the editor has taken its focus.
 */
function editorTakesFocus(): Promise<void> {
    return new Promise((resolve) => setTimeout(resolve, editorFocusDelay));
}

/**
 * Wraps a simulated user so that a click into an editor (also the one `type` makes) gives it the moment it needs before
 * the keys come, as a real person does, and everything else is the simulated user's own.
 * @param user The simulated user.
 * @returns The same user, patient with editors.
 */
export function withEditorFocus(user: UserEvent): UserEvent {
    return new Proxy(user, {
        get(target, property) {
            if (property === "click") {
                return async (element: Element, ...rest: [] | [unknown]) => {
                    await (target.click as (element: Element, ...rest: unknown[]) => Promise<void>)(element, ...rest);
                    if (isEditor(element)) {
                        await editorTakesFocus();
                    }
                };
            }

            if (property === "type") {
                return async (element: Element, text: string, options?: Parameters<UserEvent["type"]>[2]) => {
                    if (!isEditor(element) || options?.skipClick) {
                        return target.type(element, text, options);
                    }

                    await target.click(element);
                    await editorTakesFocus();
                    return target.type(element, text, { ...options, skipClick: true });
                };
            }

            return Reflect.get(target, property, target) as unknown;
        },
    });
}
