import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makePage, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { answerQuestion } from "@/features/documents/testing/helpers";
import { ReassignDocumentsPage } from "./ReassignDocumentsPage";
import { SignerGroupsPage } from "./SignerGroupsPage";

/**
 * A person of a search.
 * @param id The identifier.
 * @param fullName The name.
 * @returns The person.
 */
function person(id: string, fullName: string): Schemas["UserLookupItemDto"] {
    return { id, fullName, email: `${id}@example.com`, position: "Бухгалтер", photoId: null };
}

describe("SignerGroupsPage", () => {
    it("creates a group of people", async () => {
        mockApi("get", "/api/v1/signer-groups", []);
        mockApi("get", "/api/v1/signer-groups/people", [person("u-1", "Коваль Ірина")]);
        const created = mockApi("post", "/api/v1/signer-groups", { id: "g-1" });
        const { user } = renderPage(<SignerGroupsPage />, { path: "/documents/groups" });

        await user.click(await screen.findByRole("button", { name: "Нова група" }));
        const dialog = await screen.findByRole("dialog");
        await user.click(within(dialog).getByRole("button", { name: "Зберегти групу" }));
        expect(within(dialog).getByText("Вкажіть назву групи.")).toBeInTheDocument();

        await user.type(within(dialog).getByRole("textbox", { name: /Назва групи/ }), "Бухгалтерія");
        await user.type(within(dialog).getByRole("searchbox"), "Кова");
        await user.click(await within(dialog).findByRole("button", { name: /Коваль Ірина/ }));
        await user.click(within(dialog).getByRole("button", { name: "Зберегти групу" }));

        await waitFor(() => expect(created[0]?.body).toEqual({ name: "Бухгалтерія", memberIds: ["u-1"] }));
    });

    it("shows ten groups a page and sorts them by a column", async () => {
        mockApi(
            "get",
            "/api/v1/signer-groups",
            Array.from({ length: 12 }, (_, index) => ({
                id: `g-${index}`,
                name: `Група ${index}`,
                members: [person("u-1", "Коваль Ірина")],
            })),
        );
        const { user } = renderPage(<SignerGroupsPage />, { path: "/documents/groups" });

        const table = await screen.findByRole("table");
        expect(within(table).getAllByRole("row")).toHaveLength(11);
        await user.click(screen.getByRole("link", { name: "2" }));
        await waitFor(() => expect(within(screen.getByRole("table")).getAllByRole("row")).toHaveLength(3));

        await user.click(screen.getByRole("button", { name: "Група" }));
        await user.click(screen.getByRole("button", { name: "Група" }));
        expect(screen.getByRole("columnheader", { name: /^Група/ })).toHaveAttribute("aria-sort", "descending");
        const rows = within(screen.getByRole("table")).getAllByRole("row");
        expect(rows).toHaveLength(11);
        expect(rows[1]).toHaveTextContent("Група 11");
    });

    it("changes a group: its name, its people and the revision it was read with", async () => {
        const group = {
            id: "g-1",
            name: "Канцелярія",
            members: [person("u-1", "Коваль Ірина"), person("u-2", "Бондар Олег")],
            revision: "7",
        };
        mockApi("get", "/api/v1/signer-groups", [group]);
        const updated = mockApi("put", "/api/v1/signer-groups/{id}", problem(409, "signer_group_taken", "Група з такою назвою вже є."));
        const { user } = renderPage(<SignerGroupsPage />, { path: "/documents/groups" });

        await user.click(await screen.findByRole("button", { name: "Редагувати групу «Канцелярія»" }));
        const dialog = within(await screen.findByRole("dialog", { name: "Редагувати групу" }));
        await user.click(dialog.getByRole("button", { name: "Прибрати з групи: Коваль Ірина" }));
        await user.click(dialog.getByRole("button", { name: "Зберегти групу" }));

        expect(await dialog.findByText("Група з такою назвою вже є.")).toBeInTheDocument();
        expect(updated[0]?.body).toEqual({ name: "Канцелярія", memberIds: ["u-2"], revision: "7" });
        await user.click(dialog.getByRole("button", { name: "Скасувати" }));
        await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    });

    it("asks for the people of a group without any", async () => {
        const created = mockApi("post", "/api/v1/signer-groups", { id: "g-1" });
        mockApi("get", "/api/v1/signer-groups", []);
        const { user } = renderPage(<SignerGroupsPage />, { path: "/documents/groups" });

        await user.click(await screen.findByRole("button", { name: "Нова група" }));
        const dialog = within(await screen.findByRole("dialog"));
        await user.type(dialog.getByRole("textbox", { name: /Назва групи/ }), "Канцелярія");
        await user.click(dialog.getByRole("button", { name: "Зберегти групу" }));

        expect(dialog.getByText("Додайте до групи хоча б одну людину.")).toBeInTheDocument();
        expect(dialog.getByRole("searchbox")).toHaveFocus();
        expect(created).toHaveLength(0);
    });

    it("deletes a group only after a question and says when it could not", async () => {
        mockApi("get", "/api/v1/signer-groups", [
            { id: "g-1", name: "Канцелярія", members: [person("u-1", "Коваль Ірина")], revision: "7" },
        ]);
        const removed = mockApi("delete", "/api/v1/signer-groups/{id}", problem(409, "signer_group_in_use", "Групу обрано в маршруті."));
        const { user } = renderPage(<SignerGroupsPage />, { path: "/documents/groups" });

        await user.click(await screen.findByRole("button", { name: "Видалити групу «Канцелярія»" }));
        await answerQuestion(user, "Видалити групу");
        expect(await screen.findByText("Групу обрано в маршруті.")).toBeInTheDocument();

        mockApi("delete", "/api/v1/signer-groups/{id}", 204);
        await user.click(screen.getByRole("button", { name: "Видалити групу «Канцелярія»" }));
        await answerQuestion(user, "Видалити групу");
        expect(await screen.findByText("Групу видалено")).toBeInTheDocument();
        expect(removed).toHaveLength(1);
    });
});

describe("ReassignDocumentsPage", () => {
    it("shows the documents of a person and gives them to another after a question", async () => {
        mockApi("get", "/api/v1/document-reassignments/people", ({ query }) =>
            Response.json(query.get("awaited") === "true" ? [person("u-1", "Коваль Ірина")] : [person("u-2", "Шевчук Петро")]),
        );
        const previews = mockApi(
            "get",
            "/api/v1/document-reassignments/preview",
            makePage<Schemas["ReassignableDocumentDto"]>([
                { id: "d-1", registrationNumber: "2026/1", title: "Договір", role: "Approve", dueAt: null, obstacle: null },
                { id: "d-2", registrationNumber: "2026/2", title: "Акт", role: "Sign", dueAt: null, obstacle: "OnRoute" },
            ]),
        );
        const sent = mockApi("post", "/api/v1/document-reassignments", { replaced: 1, skipped: 1, remaining: 0 });
        const { user } = renderPage(<ReassignDocumentsPage />, { path: "/documents/reassignment" });

        await user.type(await screen.findByRole("searchbox", { name: "Кого замінити" }), "Кова");
        await user.click(await screen.findByRole("button", { name: /Коваль Ірина/ }));
        await user.type(screen.getByRole("searchbox", { name: "Хто діятиме" }), "Шевч");
        await user.click(await screen.findByRole("button", { name: /Шевчук Петро/ }));

        expect(await screen.findByText("Уже є в маршруті")).toBeInTheDocument();
        expect(previews.at(-1)?.query.get("PageSize")).toBe("10");
        for (const [heading, key] of [
            ["Документ", "document"],
            ["Роль", "role"],
            ["Строк", "due"],
            ["Заміна", "obstacle"],
        ] as const) {
            await user.click(within(await screen.findByRole("columnheader", { name: heading })).getByRole("button"));
            await waitFor(() => expect(previews.at(-1)?.query.get("SortBy")).toBe(key));
        }

        await user.click(await screen.findByRole("button", { name: "Замінити в документах (2)" }));
        await answerQuestion(user, "Замінити учасника");

        expect(await screen.findByText("Замінено в документах: 1")).toBeInTheDocument();
        expect(screen.getByText(/Залишено без змін: 1/)).toBeInTheDocument();
        expect(sent[0]?.body).toEqual({ fromId: "u-1", toId: "u-2" });
    });
});
