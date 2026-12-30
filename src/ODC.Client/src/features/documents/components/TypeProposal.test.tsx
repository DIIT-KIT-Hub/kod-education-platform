import { screen } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import { makeCapture } from "@/features/documents/testing/helpers";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { TypeProposal, type TypeProposalProps } from "./TypeProposal";

/** An order the file looks like. */
const order: Schemas["TypeSuggestionDto"] = { typeId: "t-1", name: "Наказ", level: "Reliable", signs: ["НАКАЗУЮ", "наказ №"] };

/** A memo the file looks like as much. */
const memo: Schemas["TypeSuggestionDto"] = { typeId: "t-2", name: "Службова записка", level: "Reliable", signs: [] };

/**
 * Shows the proposal under a choice of the type.
 * @param capture What was read of the file, or null.
 * @param changes What differs from a form whose type nobody chose.
 * @returns The page and what the person took.
 */
function show(capture: Schemas["CaptureDto"] | null, changes: Partial<TypeProposalProps> = {}) {
    const onTake = vi.fn();

    /** The proposal with what was put aside. */
    function Form() {
        const [dismissed, setDismissed] = useState<ReadonlySet<string>>(new Set());
        const nothing = () => undefined;
        return (
            <div>
                <input aria-label="Вид" />
                <TypeProposal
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
                    offered={["t-1", "t-2"]}
                    current=""
                    isChosen={false}
                    onTake={onTake}
                    {...changes}
                />
            </div>
        );
    }

    return { ...renderPage(<Form />), onTake };
}

describe("TypeProposal", () => {
    it("offers the one type the file looks like, with what speaks for it, and goes once it is taken", async () => {
        const { user, onTake } = show(makeCapture({ types: [order] }));
        expect(screen.getByRole("group", { name: "Знайдено у файлі: Вид документа" })).toHaveTextContent("Надійно");
        expect(screen.getByText("знайдено: «НАКАЗУЮ», «наказ №»")).toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: "Взяти: Вид документа, Наказ" }));

        expect(onTake).toHaveBeenCalledWith("t-1");
        expect(screen.queryByRole("group", { name: "Знайдено у файлі: Вид документа" })).not.toBeInTheDocument();
    });

    it("lets the person choose between equally likely types, and says that a scan was recognized", async () => {
        const { user, onTake } = show(makeCapture({ source: "Recognized", types: [order, memo] }));
        expect(screen.getByText("Файл однаково схожий на кілька видів. Оберіть один:")).toBeInTheDocument();
        expect(screen.getByText("Наказ: знайдено: «НАКАЗУЮ», «наказ №»")).toBeInTheDocument();
        expect(screen.getByRole("group", { name: "Знайдено у файлі: Вид документа" })).toHaveTextContent("Зі скана — можливі помилки");

        await user.click(screen.getByRole("button", { name: "Взяти: Вид документа, Службова записка" }));

        expect(onTake).toHaveBeenCalledWith("t-2");
    });

    it("is put aside without taking anything", async () => {
        const { user, onTake } = show(makeCapture({ types: [order] }));

        await user.click(screen.getByRole("button", { name: "Прибрати пропозицію: Вид документа" }));

        expect(screen.queryByRole("group", { name: "Знайдено у файлі: Вид документа" })).not.toBeInTheDocument();
        expect(onTake).not.toHaveBeenCalled();
    });

    it("only notes what the file looks like once the person chose another type", () => {
        show(makeCapture({ types: [order] }), { current: "t-2", isChosen: true });

        expect(screen.getByText("Файл схожий на: Наказ")).toBeInTheDocument();
        expect(screen.queryByRole("button")).not.toBeInTheDocument();
    });

    it("says nothing of a type the form does not offer, of the chosen one or before the file is read", () => {
        const other = show(makeCapture({ types: [order] }), { offered: ["t-2"] });
        expect(screen.queryByText(/Наказ/)).not.toBeInTheDocument();
        other.unmount();
        const chosen = show(makeCapture({ types: [order] }), { current: "t-1", isChosen: true });
        expect(screen.queryByText(/Наказ/)).not.toBeInTheDocument();
        chosen.unmount();
        show(null);
        expect(screen.queryByRole("group")).not.toBeInTheDocument();
    });
});
