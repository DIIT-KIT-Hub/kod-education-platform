import { screen } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import { renderPage } from "@/test/render";
import { StageLimitField } from "./StageLimitField";

/**
 * Renders the field with a state of its own.
 * @param initial The days it starts with.
 * @returns The page and the changes.
 */
function renderField(initial?: number) {
    const onChange = vi.fn();

    /**
     * Keeps the days like a form.
     * @returns The field.
     */
    function Form() {
        const [value, setValue] = useState(initial);
        return (
            <StageLimitField
                number={2}
                value={value}
                onChange={(next) => {
                    onChange(next);
                    setValue(next);
                }}
            />
        );
    }

    return { onChange, ...renderPage(<Form />) };
}

describe("StageLimitField", () => {
    it("takes the days and nothing but digits", async () => {
        const { user, onChange } = renderField();
        const field = screen.getByRole("textbox", { name: "Строк етапу 2, днів" });

        await user.type(field, "1x4");

        expect(field).toHaveValue("14");
        expect(onChange).toHaveBeenLastCalledWith(14);
    });

    it("keeps the days within a year and takes the deadline away with the last digit", async () => {
        const { user, onChange } = renderField();
        const field = screen.getByRole("textbox", { name: "Строк етапу 2, днів" });

        await user.type(field, "999");
        expect(field).toHaveValue("365");

        await user.clear(field);
        expect(onChange).toHaveBeenLastCalledWith(undefined);
        await user.type(field, "0");
        expect(field).toHaveValue("");
    });
});
