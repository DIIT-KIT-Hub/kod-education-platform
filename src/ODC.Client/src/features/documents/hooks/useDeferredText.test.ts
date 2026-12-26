import { act, renderHook } from "@testing-library/react";
import { createRef } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { textPause, useDeferredText, type DeferredTextHandle } from "./useDeferredText";

beforeEach(() => {
    vi.useFakeTimers();
});

afterEach(() => {
    vi.useRealTimers();
});

/**
 * Runs the hook of an editor.
 * @returns What it returned, with the calls of the form and its handle.
 */
function start() {
    const onChange = vi.fn<(html: string) => void>();
    const text = createRef<DeferredTextHandle>();
    return { ...renderHook(() => useDeferredText(onChange, text)), onChange, text };
}

describe("useDeferredText", () => {
    it("tells the first change at once and reads the rest a single time when the typing rests", () => {
        const { result, onChange, text } = start();
        const reads = ["a", "ab", "abc"].map((html) => vi.fn(() => html));

        act(() => {
            reads.forEach((read) => result.current.changed(read));
        });
        expect(onChange.mock.calls).toEqual([["a"]]);
        expect(reads[1]).not.toHaveBeenCalled();
        expect(text.current?.untold()).toBe("abc");

        act(() => {
            vi.advanceTimersByTime(textPause);
        });
        expect(onChange.mock.calls).toEqual([["a"], ["abc"]]);
        expect(reads[1]).not.toHaveBeenCalled();
        expect(text.current?.untold()).toBeNull();
    });

    it("tells the rest at once when the focus leaves, and nothing twice", () => {
        const { result, onChange } = start();
        act(() => {
            result.current.changed(() => "a");
            result.current.changed(() => "ab");
            result.current.settle();
            result.current.settle();
        });

        act(() => {
            vi.advanceTimersByTime(textPause);
        });
        expect(onChange.mock.calls).toEqual([["a"], ["ab"]]);
    });

    it("tells nothing once the editor is gone", () => {
        const { result, onChange, unmount } = start();
        act(() => {
            result.current.changed(() => "a");
            result.current.changed(() => "ab");
        });
        unmount();

        vi.advanceTimersByTime(textPause);
        expect(onChange.mock.calls).toEqual([["a"]]);
    });
});
