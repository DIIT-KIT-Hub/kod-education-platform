/**
 * Whether the page of a visit is still open. Work that takes a while asks it before every step, so nothing is signed or
 * sent once the page was left, and what the work holds on the server is let go at once.
 */
export class Presence {
    private departures = 0;
    private undo: (() => void) | null = null;

    /**
     * Begins a piece of work.
     * @param undo What lets go of what the work holds when the page is left.
     * @returns Tells whether the page was left since.
     */
    begin(undo: (() => void) | null = null): () => boolean {
        const before = this.departures;
        this.undo = undo;
        return () => this.departures !== before;
    }

    /**
     * Tells every piece of work that the page was left.
     */
    leave(): void {
        this.departures++;
        this.undo?.();
        this.undo = null;
    }
}
