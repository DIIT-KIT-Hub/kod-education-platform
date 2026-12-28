/**
 * What a link «Написати» of the cabinet puts into the history entry of `/chats?with={userId}`: the person pressed it
 * here. An address somebody was led to from outside (an e-mail, another site) cannot carry a history state, so the
 * chats page begins a new chat by itself only with this mark and asks for a press otherwise.
 */
export const startsChat: Readonly<Record<string, unknown>> = { startChat: true };

/**
 * Whether a history entry carries the mark of {@link startsChat}.
 * @param state The state of the history entry.
 * @returns Whether the person pressed a link of the cabinet to begin the chat.
 */
export function asksToStartChat(state: unknown): boolean {
    return (
        typeof state === "object" &&
        state !== null &&
        Object.hasOwn(state, "startChat") &&
        (state as { startChat: unknown }).startChat === true
    );
}
