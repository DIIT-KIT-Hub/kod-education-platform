import { screen, waitFor, within } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { chooseOption, optionsOf } from "@/test/signing";
import { inTurn } from "@/features/documents/testing/helpers";
import type { RouteMember, RouteStages } from "@/features/documents/lib/route";
import { RouteField } from "./RouteField";

/**
 * A person.
 * @param id The identifier.
 * @param fullName The name.
 * @returns The person.
 */
function person(id: string, fullName: string): Schemas["UserLookupItemDto"] {
    return { id, fullName, email: `${id}@example.com`, position: "Директор", photoId: null };
}

/**
 * Three signers one after another.
 * @returns The stages.
 */
function three(): RouteStages {
    return inTurn<RouteMember>(
        { person: person("a", "Коваль Ірина"), role: "Sign" },
        { person: person("b", "Шевчук Петро"), role: "Sign" },
        { person: person("c", "Бондар Олег"), role: "Sign" },
    ).map((stage) => stage.participants);
}

/**
 * Renders the field with a state of its own.
 * @param initial The stages it starts with.
 * @returns The page.
 */
function renderField(initial: RouteStages) {
    /**
     * Keeps the stages like a form.
     * @returns The field.
     */
    function Form() {
        const [stages, setStages] = useState(initial);
        return <RouteField stages={stages} onChange={setStages} />;
    }

    return renderPage(<Form />);
}

/**
 * The people of every stage as the field shows them.
 * @returns The names.
 */
function shown(): string[][] {
    const list = screen.queryByRole("list", { name: "Етапи маршруту" });
    return [...(list?.children ?? [])].map((stage) =>
        within(stage as HTMLElement)
            .getAllByRole("button", { name: "Прибрати" })
            .map((button) => /Коваль|Шевчук|Бондар|Мельник/.exec(button.closest("li")?.textContent ?? "")?.[0] ?? ""),
    );
}

describe("RouteField", () => {
    it("finds only the people allowed to put the seal and offers one seal a stage", async () => {
        const searches = mockApi("get", "/api/v1/documents/signers", [person("d", "Мельник Анна")]);
        const { user } = renderField(three());

        await chooseOption(user, "Що має зробити", "Накладає печатку організації");
        expect(screen.getByText("Пошук показує лише тих, кому дозволено накладати печатку організації.")).toBeInTheDocument();
        expect(screen.queryByText("Посаду або групу")).not.toBeInTheDocument();
        await user.type(screen.getByRole("searchbox"), "Ме");
        await user.click(await screen.findByRole("button", { name: /Мельник Анна/ }));
        expect(searches.at(-1)?.query.get("role")).toBe("Seal");
        expect(shown()).toEqual([["Коваль"], ["Шевчук"], ["Бондар"], ["Мельник"]]);

        // Another one on the same stage is not offered.
        await user.click(screen.getByRole("button", { name: "Додати учасника до етапу 4" }));
        expect(screen.getByText(/На етапі може бути одна печатка/)).toBeInTheDocument();
        expect(screen.queryByRole("searchbox")).not.toBeInTheDocument();
    });

    it("makes nobody the keeper of the seal by a change of role", async () => {
        const { user } = renderField(three());

        expect(await optionsOf(user, "Що має зробити Коваль Ірина")).not.toContain("Накладає печатку організації");
    });

    it("adds people in a role to a new stage or to a chosen one", async () => {
        mockApi("get", "/api/v1/documents/signers", [person("d", "Мельник Анна")]);
        const { user } = renderField(three());
        expect(await optionsOf(user, "Куди додати")).toEqual(["Новий етап", "Етап 1", "Етап 2", "Етап 3"]);

        await chooseOption(user, "Що має зробити", "Погоджує");
        await user.click(screen.getByRole("button", { name: "Додати учасника до етапу 2" }));
        const search = screen.getByRole("searchbox");
        expect(search).toHaveFocus();
        await user.type(search, "Ме");
        await user.click(await screen.findByRole("button", { name: /Мельник Анна/ }));

        expect(shown()).toEqual([["Коваль"], ["Шевчук", "Мельник"], ["Бондар"]]);
        expect(screen.getByRole("combobox", { name: "Що має зробити Мельник Анна" })).toHaveTextContent("Погоджує");
        expect(screen.getByText("Мельник Анна: додано до етапу 2")).toBeInTheDocument();
    });

    it("moves people between stages with the keyboard and keeps the focus on them", async () => {
        const { user } = renderField(three());
        const later = screen.getAllByRole("button", { name: "На етап пізніше" })[1] as HTMLElement;
        later.focus();
        await user.keyboard("{Enter}");

        expect(shown()).toEqual([["Коваль"], ["Бондар", "Шевчук"]]);
        expect(screen.getByText("Шевчук Петро: етап 2 з 2")).toBeInTheDocument();
        await waitFor(() => expect(document.activeElement?.closest("li")).toHaveTextContent("Шевчук Петро"));

        // Beyond the last stage a person who is not alone gets one of their own.
        await user.keyboard("{Enter}");
        expect(shown()).toEqual([["Коваль"], ["Бондар"], ["Шевчук"]]);
        // There the button is off, so its neighbour takes the focus.
        await waitFor(() => expect(document.activeElement).toHaveAccessibleName("На етап раніше"));
    });

    it("moves whole stages and closes up when one is left empty", async () => {
        const { user } = renderField(three());
        expect(screen.getByRole("button", { name: "Перемістити етап 1 вище" })).toBeDisabled();
        await user.click(screen.getByRole("button", { name: "Перемістити етап 3 вище" }));
        expect(shown()).toEqual([["Коваль"], ["Бондар"], ["Шевчук"]]);

        await user.click(screen.getAllByRole("button", { name: "Прибрати" })[0] as HTMLElement);
        expect(shown()).toEqual([["Бондар"], ["Шевчук"]]);
    });

    it("takes people off with the keyboard, tells of it and keeps the focus on the route", async () => {
        const { user } = renderField(three());
        const last = screen.getAllByRole("button", { name: "Прибрати" })[2] as HTMLElement;
        expect(last).toHaveAccessibleDescription("Бондар Олег");
        last.focus();
        await user.keyboard("{Enter}");

        expect(shown()).toEqual([["Коваль"], ["Шевчук"]]);
        expect(screen.getByText("Прибрано: Бондар Олег")).toBeInTheDocument();
        await waitFor(() => expect(document.activeElement).toHaveAccessibleDescription("Шевчук Петро"));

        await user.keyboard("{Enter}");
        await waitFor(() => expect(document.activeElement).toHaveAccessibleDescription("Коваль Ірина"));
        await user.keyboard("{Enter}");
        await waitFor(() => expect(screen.getByRole("searchbox")).toHaveFocus());
    });

    it("gives every stage a deadline of its own", async () => {
        const { user } = renderField(three());
        await user.type(screen.getByRole("textbox", { name: "Строк етапу 2, днів" }), "7");
        await user.click(screen.getByRole("button", { name: "Перемістити етап 2 вище" }));

        expect(screen.getByRole("textbox", { name: "Строк етапу 1, днів" })).toHaveValue("7");
        expect(screen.getByRole("textbox", { name: "Строк етапу 2, днів" })).toHaveValue("");
    });

    it("addresses a step to a group or a position", async () => {
        const calls = mockApi("get", "/api/v1/route-addressees", [
            { kind: "Group", sourceId: "g-1", roleId: null, name: "Бухгалтерія" },
            { kind: "Position", sourceId: "unit-1", roleId: "role-1", name: "Головний бухгалтер, Фінансовий відділ" },
        ]);
        const { user } = renderField([]);
        await user.click(screen.getByRole("radio", { name: "Посаду або групу" }));
        await user.type(screen.getByRole("searchbox"), "бух");
        await user.click(await screen.findByRole("button", { name: /^Бухгалтерія/ }));

        expect(calls[0]?.query.get("term")).toBe("бух");
        expect(screen.getByText("Група: діє будь-хто з неї")).toBeInTheDocument();
        expect(screen.getByRole("list", { name: "Етапи маршруту" })).toHaveTextContent("Бухгалтерія");

        // What is on the route already is not offered again.
        await user.type(screen.getByRole("searchbox"), "бух");
        expect(await screen.findByRole("button", { name: /^Головний бухгалтер/ })).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: /^Бухгалтерія/ })).not.toBeInTheDocument();
    });

    it("offers no search once the route is full", () => {
        renderField([Array.from({ length: 50 }, (_, index) => ({ person: person(`x${index}`, `Особа ${index}`), role: "Sign" as const }))]);

        expect(screen.queryByRole("searchbox")).not.toBeInTheDocument();
        expect(screen.getByText("У маршруті вже найбільша кількість учасників: 50.")).toBeInTheDocument();
    });
});
