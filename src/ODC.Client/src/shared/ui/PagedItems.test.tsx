import { screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { renderPage } from "@/test/render";
import { PagedItems } from "./PagedItems";

/**
 * Renders a list of numbers, each with its place in the whole list.
 * @param count How many there are.
 * @returns The rendered page.
 */
function renderNumbers(count: number) {
    return renderPage(
        <PagedItems items={Array.from({ length: count }, (_, index) => `Рядок ${index + 1}`)}>
            {(shown, offset) => (
                <ol start={offset + 1}>
                    {shown.map((item) => (
                        <li key={item}>{item}</li>
                    ))}
                </ol>
            )}
        </PagedItems>,
    );
}

describe("PagedItems", () => {
    it("shows ten items and leads to the rest", async () => {
        const { user } = renderNumbers(12);
        expect(screen.getAllByRole("listitem")).toHaveLength(10);
        expect(screen.getByText("1–10 з 12")).toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: "Наступна сторінка" }));

        expect(screen.getAllByRole("listitem").map((item) => item.textContent)).toEqual(["Рядок 11", "Рядок 12"]);
        expect(screen.getByRole("list")).toHaveAttribute("start", "11");
        expect(screen.getByRole("button", { name: "Наступна сторінка" })).toBeDisabled();
    });

    it("offers no arrows while everything fits", () => {
        renderNumbers(10);
        expect(screen.getAllByRole("listitem")).toHaveLength(10);
        expect(screen.queryByRole("navigation", { name: "Сторінки" })).not.toBeInTheDocument();
    });
});
