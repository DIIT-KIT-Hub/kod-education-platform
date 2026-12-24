import { screen } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it } from "vitest";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { TagsField } from "./TagsField";

/**
 * The field with a state of its own.
 * @param props The tags at the start.
 * @returns The field and a button after it.
 */
function Example({ start = [] }: { readonly start?: readonly string[] }) {
    const [tags, setTags] = useState(start);
    return (
        <>
            <TagsField label="Теги" hint="Підказка" tags={tags} onChange={setTags} />
            <button type="button">Далі</button>
        </>
    );
}

/**
 * The tags that are on.
 * @returns Their names.
 */
function chosen(): (string | null)[] {
    return screen.queryAllByRole("button", { name: /^Прибрати тег/ }).map((button) => button.textContent);
}

describe("TagsField", () => {
    it("adds what is typed by Enter, a comma or leaving the field, each tag once", async () => {
        mockApi("get", "/api/v1/documents/tags", []);
        const { user } = renderPage(<Example />);
        const input = await screen.findByRole("textbox", { name: "Теги" });

        await user.type(input, "кадри{Enter}річний звіт,Кадри{Enter}аудит");
        expect(chosen()).toEqual(["кадри", "річний звіт"]);

        await user.click(screen.getByRole("button", { name: "Далі" }));
        expect(chosen()).toEqual(["кадри", "річний звіт", "аудит"]);
        expect(input).toHaveValue("");
    });

    it("offers the tags already used, without those that are on", async () => {
        const calls = mockApi("get", "/api/v1/documents/tags", ["Закупівлі", "Закони"]);
        const { user } = renderPage(<Example start={["Закони"]} />);

        await user.type(await screen.findByRole("textbox", { name: "Теги" }), "зак");
        await user.click(await screen.findByRole("button", { name: "Закупівлі" }));

        expect(calls.at(-1)?.query.get("term")).toBe("зак");
        expect(chosen()).toEqual(["Закони", "Закупівлі"]);
    });

    it("takes a tag off and says when there is no room for more", async () => {
        const { user } = renderPage(<Example start={Array.from({ length: 10 }, (_, index) => `тег ${index}`)} />);
        expect(await screen.findByText("Додано найбільшу кількість тегів: 10.")).toBeInTheDocument();
        expect(screen.getByRole("textbox", { name: "Теги" })).toHaveAttribute("readonly");

        await user.click(screen.getByRole("button", { name: "Прибрати тег «тег 3»" }));

        expect(chosen()).toHaveLength(9);
        expect(screen.getByText("Підказка")).toBeInTheDocument();
    });
});
