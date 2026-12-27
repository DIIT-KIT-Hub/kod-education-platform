import { screen, waitFor } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { makeCapture, makeCapturedValue } from "@/features/documents/testing/helpers";
import { CaptureProposal } from "./CaptureProposal";

/**
 * Props of {@link Form}.
 */
interface FormProps {
    /** What was read. */
    readonly capture: Schemas["CaptureDto"];
    /** What the field holds at first. */
    readonly start?: string;
}

/**
 * A field with its proposal, like a form has them.
 * @param props The props.
 * @returns The field.
 */
function Form({ capture, start = "" }: FormProps) {
    const [value, setValue] = useState(start);
    const [dismissed, setDismissed] = useState<ReadonlySet<string>>(new Set());

    /** Does nothing: no file is read here. */
    function nothing(): void {
        // The reading is given by the test.
    }

    return (
        <div>
            <input aria-label="Номер" value={value} onChange={(event) => setValue(event.target.value)} />
            <CaptureProposal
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
                slot="number"
                field="Number"
                label="Номер"
                current={value}
                onTake={setValue}
            />
        </div>
    );
}

/** A file with a number. */
const capture = makeCapture({ values: [makeCapturedValue()] });

describe("CaptureProposal", () => {
    it("shows the value with its level, reasons and place, and fills the field only by the button", async () => {
        const { user } = renderPage(<Form capture={capture} />);

        const field = await screen.findByRole("textbox", { name: "Номер" });
        expect(field).toHaveValue("");
        expect(screen.getByText("Надійно")).toBeInTheDocument();
        expect(screen.getByText("стоїть поруч зі словом, яке його називає")).toBeInTheDocument();
        expect(screen.getByText("«Вих. № 158/01-12 від 03.12.2026»")).toBeInTheDocument();

        // By the keyboard: from the field to the button, Enter takes, and the field may be changed.
        await user.click(field);
        await user.tab();
        expect(screen.getByRole("button", { name: "Взяти: Номер, 158/01-12" })).toHaveFocus();
        await user.keyboard("{Enter}");
        expect(field).toHaveValue("158/01-12");
        expect(screen.queryByRole("group")).not.toBeInTheDocument();
        await waitFor(() => expect(field).toHaveFocus());
    });

    it("goes away without filling anything", async () => {
        const { user } = renderPage(<Form capture={capture} />);

        await user.click(await screen.findByRole("button", { name: "Прибрати пропозицію: Номер" }));

        expect(screen.queryByRole("group")).not.toBeInTheDocument();
        expect(screen.getByRole("textbox", { name: "Номер" })).toHaveValue("");
    });

    it("only tells what the file says beside a filled field", async () => {
        renderPage(<Form capture={capture} start="159" />);

        expect(await screen.findByText("У файлі: 158/01-12")).toBeInTheDocument();
        expect(screen.queryByRole("button")).not.toBeInTheDocument();
        expect(screen.getByRole("textbox", { name: "Номер" })).toHaveValue("159");
    });

    it("marks a value read from a scan", async () => {
        renderPage(<Form capture={{ ...capture, source: "Recognized" }} />);

        expect(await screen.findByText(/Зі скана — можливі помилки/)).toBeInTheDocument();
    });
});
