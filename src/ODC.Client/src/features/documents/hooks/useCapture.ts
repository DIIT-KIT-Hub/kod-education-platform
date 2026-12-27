import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import type { CaptureDto } from "@/shared/api/schema";
import { captureQuery, type CaptureRequest, type CaptureTarget } from "@/features/documents/api/captureApi";

/**
 * What a form knows of the data in its file. Nothing of it reaches the form by itself.
 */
export interface CaptureReading {
    /** What was found, or null: nothing was read yet, or the reading failed. */
    readonly capture: CaptureDto | null;
    /** What is under way, if anything. */
    readonly busy: "reading" | "recognizing" | null;
    /** Why the last reading failed. */
    readonly error: Error | null;
    /** The proposals the person put away, by the names of their fields. */
    readonly dismissed: ReadonlySet<string>;
    /** Reads a file; what was found in the former one is forgotten. */
    readonly read: (target: CaptureTarget) => void;
    /** Recognizes the words of the scan. */
    readonly recognize: () => void;
    /** Tries again after a failure. */
    readonly retry: () => void;
    /** Forgets the file: it is no longer the one of the form. */
    readonly forget: () => void;
    /** Puts the proposal of a field away. */
    readonly dismiss: (slot: string) => void;
}

/** No proposal was put away. */
const none: ReadonlySet<string> = new Set();

/**
 * Reads the data of a form's file: at once for its text, and once the person asks for it by the words of a scan. What the
 * text gave stays on the screen while the scan is recognized, and when that fails.
 * @returns The reading.
 */
export function useCapture(): CaptureReading {
    const [request, setRequest] = useState<CaptureRequest | null>(null);
    const [recognizing, setRecognizing] = useState(false);
    const [dismissed, setDismissed] = useState(none);
    const text = useQuery(captureQuery(request, false));
    const scan = useQuery({ ...captureQuery(request, true), enabled: request !== null && recognizing });
    const last = recognizing ? scan : text;
    const busy = request !== null && last.isFetching;

    /**
     * Begins with another file, or with none.
     * @param next The reading.
     */
    function begin(next: CaptureRequest | null): void {
        setRequest(next);
        setRecognizing(false);
        setDismissed(none);
    }

    return {
        capture: scan.data ?? text.data ?? null,
        busy: busy ? (recognizing ? "recognizing" : "reading") : null,
        error: busy ? null : last.error,
        dismissed,
        read: (target) => begin({ id: crypto.randomUUID(), target }),
        recognize: () => setRecognizing(true),
        retry: () => void last.refetch(),
        forget: () => begin(null),
        dismiss: (slot) => setDismissed((current) => new Set([...current, slot])),
    };
}
