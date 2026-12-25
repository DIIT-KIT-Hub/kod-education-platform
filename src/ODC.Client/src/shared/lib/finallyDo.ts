/**
 * Runs asynchronous work and calls `onEnd` once it is over, whether it succeeded or failed; a failure still reaches the
 * caller. It stands outside components on purpose: the React Compiler gives up, without a word, on a whole component or
 * hook that holds `try … finally` (or a `try` without `catch`), so a compiled component lowers its busy flag through
 * this function instead.
 * @param work The work.
 * @param onEnd Called when the work is over.
 * @returns What the work returned.
 */
export async function finallyDo<T>(work: () => Promise<T>, onEnd: () => void): Promise<T> {
    try {
        return await work();
    } finally {
        onEnd();
    }
}
