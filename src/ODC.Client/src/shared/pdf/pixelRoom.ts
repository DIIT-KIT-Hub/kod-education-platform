/**
 * A place taken in a {@link PixelRoom}.
 */
interface Waiting {
    /** The pixels asked for. */
    readonly pixels: number;
    /** Lets the page go on. */
    readonly enter: () => void;
}

/**
 * Keeps the images of the pages drawn at once within a limit (review R3-F01): the viewer draws every page near the window
 * together, and several of them, each just under the limit of a page, closed the tab. A page of ordinary scans waits for
 * nobody.
 */
export class PixelRoom {
    private taken = 0;
    private readonly waiting: Waiting[] = [];

    /**
     * Creates the room.
     * @param limit The most pixels at once.
     */
    constructor(private readonly limit: number) {}

    /**
     * Does something once there is room for its pixels, in the order of asking.
     * @param pixels The pixels, within the limit.
     * @param signal Gives the place up while it is waited for.
     * @param work What is done.
     * @returns What the work returned.
     */
    async run<T>(pixels: number, signal: AbortSignal, work: () => Promise<T>): Promise<T> {
        await this.enter(pixels, signal);
        try {
            return await work();
        } finally {
            this.taken -= pixels;
            this.admit();
        }
    }

    /**
     * Waits for room.
     * @param pixels The pixels.
     * @param signal Gives the place up.
     * @returns Settles once they are counted.
     */
    private enter(pixels: number, signal: AbortSignal): Promise<void> {
        return new Promise((resolve, reject) => {
            const leave = () => {
                this.waiting.splice(this.waiting.indexOf(place), 1);
                reject(signal.reason instanceof Error ? signal.reason : new Error("The page is not drawn any more."));
                this.admit();
            };
            const place: Waiting = {
                pixels,
                enter: () => {
                    signal.removeEventListener("abort", leave);
                    resolve();
                },
            };
            this.waiting.push(place);
            signal.addEventListener("abort", leave, { once: true });
            this.admit();
        });
    }

    /** Lets in whoever is next, as long as there is room. */
    private admit(): void {
        for (let next = this.waiting[0]; next !== undefined && this.taken + next.pixels <= this.limit; next = this.waiting[0]) {
            this.waiting.shift();
            this.taken += next.pixels;
            next.enter();
        }
    }
}
