import { screen } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it } from "vitest";
import { makeCapture, makeCapturedValue } from "@/features/documents/testing/helpers";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { AnsweredNote } from "./AnsweredNote";

/**
 * Shows the note under a field of the form.
 * @param capture What was read of the file.
 * @returns The page.
 */
function show(capture: Schemas["CaptureDto"]) {
    /** The note with what was put aside. */
    function Form() {
        const [dismissed, setDismissed] = useState<ReadonlySet<string>>(new Set());
        const nothing = () => undefined;
        return (
            <AnsweredNote
                reading={{
                    capture,
                    busy: null,
                    error: null,
                    dismissed,
                    read: nothing,
                    recognize: nothing,
                    retry: nothing,
                    forget: nothing,
                    dismiss: (slot) => setDismissed(new Set([...dismissed, slot])),
                }}
            />
        );
    }

    return renderPage(<Form />);
}

describe("AnsweredNote", () => {
    it("names the document the letter answers, with the words of the file, until it is put aside", async () => {
        const { user } = show(
            makeCapture({
                values: [
                    makeCapturedValue({
                        field: "AnswerTo",
                        value: "2026/000012",
                        display: "2026/000012",
                        documentId: "doc-12",
                        snippet: "На № 2026/000012 від 01.12.2026",
                    }),
                ],
            }),
        );
        expect(screen.getByText("Схоже на відповідь на Ваш документ 2026/000012")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: /Відкрити документ/ })).toHaveAttribute("href", "/documents/doc-12");
        expect(screen.getByText(/На № 2026\/000012 від 01\.12\.2026/)).toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: "Прибрати підказку про відповідь на документ 2026/000012" }));

        expect(screen.queryByText(/Схоже на відповідь/)).not.toBeInTheDocument();
    });

    it("leads to no document the reader does not see, and is not there without an answer", () => {
        const { unmount } = show(
            makeCapture({ values: [makeCapturedValue({ field: "AnswerTo", display: "45-А", documentId: null, snippet: "" })] }),
        );
        expect(screen.getByText("Схоже на відповідь на Ваш документ 45-А")).toBeInTheDocument();
        expect(screen.queryByRole("link")).not.toBeInTheDocument();
        unmount();

        show(makeCapture());
        expect(screen.queryByText(/Схоже на відповідь/)).not.toBeInTheDocument();
    });
});
