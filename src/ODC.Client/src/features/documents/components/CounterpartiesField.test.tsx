import { screen } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it } from "vitest";
import { Permissions } from "@/shared/session/session";
import { makeUser, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { CounterpartiesField } from "./CounterpartiesField";
import { DocumentCounterparties } from "./DocumentCounterparties";

/** What the search finds. */
const found: Schemas["CounterpartyOptionDto"][] = [
    { id: "cp-1", kind: "LegalEntity", name: "ТОВ «Приклад»", shortName: null, code: "12345678" },
    { id: "cp-2", kind: "Individual", name: "Коваль Ірина", shortName: null, code: null },
];

/**
 * The field with a state of its own.
 * @param props The counterparties at the start.
 * @returns The field.
 */
function Editor({ start }: { readonly start: readonly Schemas["CounterpartyRefDto"][] }) {
    const [counterparties, setCounterparties] = useState(start);
    return <CounterpartiesField counterparties={counterparties} onChange={setCounterparties} />;
}

describe("CounterpartiesField", () => {
    it("finds a counterparty, adds it and does not offer it again", async () => {
        const calls = mockApi("get", "/api/v1/counterparties/options", found);
        const { user } = renderPage(<Editor start={[]} />);

        await user.type(await screen.findByRole("searchbox"), "ко");
        await user.click(await screen.findByRole("button", { name: /ТОВ «Приклад»/ }));

        expect(calls.at(-1)?.query.get("search")).toBe("ко");
        expect(screen.getByRole("button", { name: "Прибрати контрагента: ТОВ «Приклад»" })).toBeInTheDocument();

        await user.type(screen.getByRole("searchbox"), "ко");
        expect(await screen.findByRole("button", { name: /Коваль Ірина/ })).toBeInTheDocument();
        expect(screen.getAllByRole("button", { name: /ТОВ «Приклад»/ })).toHaveLength(1);
    });

    it("takes a counterparty off", async () => {
        const { user } = renderPage(<Editor start={[{ id: "cp-1", name: "ТОВ «Приклад»" }]} />);

        await user.click(await screen.findByRole("button", { name: "Прибрати контрагента: ТОВ «Приклад»" }));

        expect(screen.queryByRole("list", { name: "Контрагенти документа" })).not.toBeInTheDocument();
    });

    it("offers no more than ten", async () => {
        renderPage(<Editor start={Array.from({ length: 10 }, (_, index) => ({ id: `cp-${index}`, name: `Контрагент ${index}` }))} />);

        expect(await screen.findByText("Додано найбільшу кількість контрагентів: 10.")).toBeInTheDocument();
        expect(screen.queryByRole("searchbox")).not.toBeInTheDocument();
    });
});

describe("DocumentCounterparties", () => {
    it("links the counterparties only for whoever may open the directory", async () => {
        const counterparties = [{ id: "cp-1", name: "ТОВ «Приклад»" }];
        const author = renderPage(<DocumentCounterparties counterparties={counterparties} />);
        expect(await screen.findByRole("link", { name: "ТОВ «Приклад»" })).toHaveAttribute("href", "/counterparties/cp-1");
        author.unmount();

        renderPage(<DocumentCounterparties counterparties={counterparties} />, {
            user: makeUser({ permissions: [Permissions.documentsView] }),
        });
        expect(await screen.findByText("ТОВ «Приклад»")).toBeInTheDocument();
        expect(screen.queryByRole("link")).not.toBeInTheDocument();
    });
});
