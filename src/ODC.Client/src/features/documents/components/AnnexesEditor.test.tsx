import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { answerQuestion, makeAnnex, makeTypeOptions, typeIds } from "@/features/documents/testing/helpers";
import type { Schemas } from "@/test/factories";
import { AnnexesEditor } from "./AnnexesEditor";

/**
 * Renders the section for a document with annexes.
 * @param annexes The annexes.
 * @returns The page.
 */
function show(annexes: Schemas["AnnexDto"][]) {
    mockApi("get", "/api/v1/documents/{id}/annexes", annexes);
    return renderPage(
        <AnnexesEditor documentId="doc-1" types={makeTypeOptions()} accept=".pdf,.docx" disabled={false} onBusyChange={vi.fn()} />,
    );
}

/**
 * The drop zone of the section.
 * @returns The input.
 */
async function annexInput(): Promise<HTMLInputElement> {
    return (await screen.findByText("Додати додатки")).closest("label")?.querySelector('input[type="file"]') as HTMLInputElement;
}

describe("AnnexesEditor", () => {
    it("adds every chosen file as an annex named after it, and none of another type", async () => {
        const added = mockApi("post", "/api/v1/documents/{id}/annexes", { id: "a-1" });
        show([]);
        const files = [new File(["%PDF"], "Кошторис.pdf"), new File(["x"], "virus.exe"), new File(["PK"], "Графік.docx")];
        fireEvent.change(await annexInput(), { target: { files } });

        expect(await screen.findByText("Додатки додано")).toBeInTheDocument();
        expect(
            screen.getByText("Цей тип файлу не підтримується. Оберіть PDF, документ Office, зображення або архів ZIP."),
        ).toBeInTheDocument();
        expect(added.map(({ body }) => (body as FormData).get("title"))).toEqual(["Кошторис", "Графік"]);
        // happy-dom reads a non-ASCII file name of a form as Latin-1, so the file is told by its content.
        expect(await ((added[0]?.body as FormData).get("file") as File).text()).toBe("%PDF");
    });

    it("moves an annex and names all of them in the new order", async () => {
        const ordered = mockApi("put", "/api/v1/documents/{id}/annexes/order", 204);
        const { user } = show([makeAnnex("a"), makeAnnex("b")]);

        expect(await screen.findByRole("button", { name: "Перемістити вище: Наказ a" })).toBeDisabled();
        await user.click(screen.getByRole("button", { name: "Перемістити вище: Наказ b" }));
        await waitFor(() => expect(ordered).toHaveLength(1));
        expect(ordered[0]?.body).toEqual({ annexIds: ["b", "a"] });
    });

    it("renames an annex and keeps what the window does not show", async () => {
        const changed = mockApi("put", "/api/v1/documents/{id}/annexes/{annexId}", 204);
        const { user } = show([makeAnnex("a", { description: "За квартал", revision: 2 })]);

        await user.click(await screen.findByRole("button", { name: "Змінити додаток: Наказ a" }));
        const dialog = within(await screen.findByRole("dialog", { name: "Змінити додаток" }));
        const title = dialog.getByRole("textbox", { name: /Назва додатка/ });
        await user.clear(title);
        await user.click(dialog.getByRole("button", { name: "Зберегти додаток" }));
        expect(dialog.getByText("Вкажіть назву додатка.")).toBeInTheDocument();
        await user.type(title, "Кошторис");
        await user.click(dialog.getByRole("button", { name: "Зберегти додаток" }));

        expect(await screen.findByText("Додаток змінено")).toBeInTheDocument();
        const form = changed[0]?.body as FormData;
        expect(form.get("revision")).toBe("2");
        expect(form.get("title")).toBe("Кошторис");
        expect(form.get("description")).toBe("За квартал");
        expect(form.get("typeId")).toBe(typeIds.order);
        expect(form.has("file")).toBe(false);
    });

    it("keeps the window of an annex changed elsewhere and opens the newer version once agreed", async () => {
        const answers = [problem(409, "concurrency"), new Response(null, { status: 204 })];
        const changed = mockApi("put", "/api/v1/documents/{id}/annexes/{annexId}", () => answers.shift() as Response);
        const { user } = show([makeAnnex("a", { revision: 2 })]);
        await user.click(await screen.findByRole("button", { name: "Змінити додаток: Наказ a" }));
        const dialog = within(await screen.findByRole("dialog", { name: "Змінити додаток" }));
        await user.type(dialog.getByRole("textbox", { name: /Назва додатка/ }), " 1");
        await user.click(dialog.getByRole("button", { name: "Зберегти додаток" }));

        expect(await dialog.findByText("Додаток змінено в іншому місці")).toBeInTheDocument();
        expect(dialog.getByRole("textbox", { name: /Назва додатка/ })).toHaveValue("Наказ a 1");

        mockApi("get", "/api/v1/documents/{id}/annexes", [makeAnnex("a", { title: "Кошторис", revision: 3 })]);
        await user.click(dialog.getByRole("button", { name: "Завантажити актуальну версію" }));
        const question = await screen.findByRole("dialog", { name: "Завантажити актуальну версію?" });
        await user.click(within(question).getByRole("button", { name: "Завантажити актуальну версію" }));

        await waitFor(() => expect(screen.getByRole("textbox", { name: /Назва додатка/ })).toHaveValue("Кошторис"));
        expect(screen.queryByText("Додаток змінено в іншому місці")).not.toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Зберегти додаток" }));
        expect(await screen.findByText("Додаток змінено")).toBeInTheDocument();
        expect(changed.map(({ body }) => (body as FormData).get("revision"))).toEqual(["2", "3"]);
    });

    it("offers neither to take off nor to replace what an incoming document was received with (R9-F02)", async () => {
        const { user } = show([makeAnnex("a", { isReceived: true }), makeAnnex("b")]);

        expect(await screen.findByRole("button", { name: "Прибрати додаток: Наказ b" })).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Прибрати додаток: Наказ a" })).not.toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Змінити додаток: Наказ a" }));
        const dialog = await screen.findByRole("dialog");
        expect(within(dialog).queryByText("Замінити файл")).not.toBeInTheDocument();
        expect(within(dialog).getByText("Файл не змінюється")).toBeInTheDocument();
    });

    it("says that a signed annex becomes a document of its own, and tells the server's refusal", async () => {
        const removed = mockApi("delete", "/api/v1/documents/{id}/annexes/{annexId}", problem(409, "concurrency", "Документ змінився."));
        const { user } = show([makeAnnex("a", { canBeDeleted: false })]);

        await user.click(await screen.findByRole("button", { name: "Прибрати додаток: Наказ a" }));
        expect(await screen.findByText("Додаток «Наказ a» має підписи, тому не зникне, а стане окремим документом.")).toBeInTheDocument();
        await answerQuestion(user, "Прибрати");
        expect(await screen.findByText("Документ змінився.")).toBeInTheDocument();
        expect(removed).toHaveLength(1);
    });
});
