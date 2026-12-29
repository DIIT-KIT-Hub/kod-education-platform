import { act, fireEvent, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { renderPage } from "@/test/render";
import { keyIdleLimit, useKeyIdleLimit } from "./keyIdle";

/** What lets the key of the test go. */
const release = vi.fn();

/**
 * A window that holds a key.
 * @param props The props.
 * @param props.waits Whether the key waits for the person.
 * @returns Its name.
 */
function Holder({ waits }: { readonly waits: boolean }) {
    useKeyIdleLimit(waits, release);
    return <p>вікно</p>;
}

/**
 * Lets the faked time pass.
 * @param milliseconds How long.
 */
function pass(milliseconds: number): void {
    act(() => {
        vi.advanceTimersByTime(milliseconds);
    });
}

describe("useKeyIdleLimit", () => {
    beforeEach(() => {
        release.mockClear();
        vi.useFakeTimers({ toFake: ["setTimeout", "clearTimeout"] });
    });

    afterEach(() => {
        vi.useRealTimers();
    });

    it("lets a key go that nobody used, counting anew after every movement, and says why", () => {
        renderPage(<Holder waits />);
        pass(keyIdleLimit - 1000);
        fireEvent.pointerDown(document.body);
        pass(keyIdleLimit - 1000);
        fireEvent.keyDown(document.body, { key: "Shift" });
        pass(keyIdleLimit - 1000);
        expect(release).not.toHaveBeenCalled();

        pass(1000);

        expect(release).toHaveBeenCalledOnce();
        expect(screen.getByText(/Ключ вивільнено, бо Ви довго нічого не робили/)).toBeInTheDocument();
    });

    it("counts nothing while no key waits, and nothing more once the window is gone", () => {
        renderPage(<Holder waits={false} />).unmount();
        pass(2 * keyIdleLimit);
        renderPage(<Holder waits />).unmount();
        pass(2 * keyIdleLimit);

        expect(release).not.toHaveBeenCalled();
    });
});
