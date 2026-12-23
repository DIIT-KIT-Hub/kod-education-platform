/**
 * The confirmation a sensitive action needs (step-up authentication, audit AUTH-01): the server answers it with 403
 * `step_up_required` until the person has entered a second factor in this sign-in within the last ten minutes. The API
 * client then asks for it once (`StepUpHost` shows the dialog) and sends the refused request again, so no page handles this
 * by itself.
 */

/**
 * The code of the server's refusal. A change of one's own e-mail without the authenticator's code is refused with it too,
 * as a 400: that code travels with the request itself, so the profile's form asks for it and not the dialog.
 */
export const stepUpRequiredCode = "step_up_required";

/**
 * The question on screen: the promise every request refused meanwhile waits for, and how it is settled.
 */
interface StepUpQuestion {
    /** Whether the person confirmed. */
    readonly answer: Promise<boolean>;
    /** Settles the promise. */
    readonly settle: (confirmed: boolean) => void;
}

let question: StepUpQuestion | null = null;

/**
 * How many times the person has confirmed since the page opened.
 */
let confirmations = 0;

const listeners = new Set<() => void>();

/**
 * Replaces the question and tells the host.
 * @param next The question, or null when it is answered.
 */
function update(next: StepUpQuestion | null): void {
    question = next;
    listeners.forEach((listener) => listener());
}

/**
 * Subscribes to the question.
 * @param listener Called when it appears and when it is answered.
 * @returns The unsubscribe function.
 */
export function subscribeStepUp(listener: () => void): () => void {
    listeners.add(listener);
    return () => listeners.delete(listener);
}

/**
 * Whether a request waits for a confirmation now.
 * @returns True while the dialog must be shown.
 */
export function stepUpAsked(): boolean {
    return question !== null;
}

/**
 * Answers the question: the refused requests are sent again, or keep their refusal.
 * @param confirmed Whether the server accepted the second factor.
 */
export function settleStepUp(confirmed: boolean): void {
    if (question === null) {
        return;
    }

    if (confirmed) {
        confirmations += 1;
    }

    question.settle(confirmed);
    update(null);
}

/**
 * Asks the person for the confirmation; requests refused while the dialog is open share its answer.
 * @returns Whether the person confirmed (never when nothing on the page can ask).
 */
function askStepUp(): Promise<boolean> {
    if (question !== null) {
        return question.answer;
    }

    if (listeners.size === 0) {
        return Promise.resolve(false);
    }

    let settle: (confirmed: boolean) => void = () => undefined;
    const answer = new Promise<boolean>((resolve) => {
        settle = resolve;
    });
    update({ answer, settle });
    return answer;
}

/**
 * Whether an answer refuses the request only until the person confirms it.
 * @param response The answer (its body stays unread).
 * @returns True for 403 `step_up_required`.
 */
async function needsStepUp(response: Response): Promise<boolean> {
    if (response.status !== 403) {
        return false;
    }

    try {
        const problem: unknown = await response.clone().json();
        return typeof problem === "object" && problem !== null && "code" in problem && problem.code === stepUpRequiredCode;
    } catch {
        // Not a problem of the server (a proxy's page): an ordinary refusal.
        return false;
    }
}

/**
 * Sends a request; one refused until the person confirms it is sent once more after the confirmation. When they decline, the
 * refusal is the answer. The server refuses before it reads or changes anything, so the second request repeats nothing.
 * @param request The request.
 * @returns The answer.
 */
export async function fetchWithStepUp(request: Request): Promise<Response> {
    // Only a change can be refused so, and a body is sent once: the copy is what goes out again.
    const again = request.method === "GET" || request.method === "HEAD" ? null : request.clone();
    const before = confirmations;
    const response = await fetch(request);
    if (again === null || !(await needsStepUp(response))) {
        return response;
    }

    // A request sent before the confirmation and refused after it needs no second one.
    return confirmations !== before || (await askStepUp()) ? fetch(again) : response;
}
