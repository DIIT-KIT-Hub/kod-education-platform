import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { json, mockApi, problem } from "@/test/server";
import { DocumentPacksPage } from "./DocumentPacksPage";

/**
 * A pack of the list.
 * @param changes What differs from a pack that was never added.
 * @returns The pack.
 */
function makePack(changes: Partial<Schemas["DocumentPackDto"]> = {}): Schemas["DocumentPackDto"] {
    return {
        id: "hr",
        version: 1,
        name: "Кадрові документи",
        description: "Накази та заяви працівників.",
        types: ["Наказ про відпустку", "Заява про відпустку"],
        installation: null,
        ...changes,
    };
}

/**
 * A type of a preview.
 * @param changes What differs from a type that is created as usual.
 * @returns The type.
 */
function makeType(changes: Partial<Schemas["DocumentPackTypeDto"]> = {}): Schemas["DocumentPackTypeDto"] {
    return {
        code: "hr-leave",
        name: "Наказ про відпустку",
        description: "Надання відпустки працівникові.",
        numberTemplate: "{yyyy}/{n}-к-вп",
        hasOwnNumbers: true,
        fields: ["ПІБ працівника", "Перший день"],
        state: "New",
        existingId: null,
        ...changes,
    };
}

/**
 * The plan of the pack.
 * @param changes What differs.
 * @returns The preview.
 */
function makePreview(changes: Partial<Schemas["DocumentPackPreviewDto"]> = {}): Schemas["DocumentPackPreviewDto"] {
    return {
        id: "hr",
        name: "Кадрові документи",
        description: "Накази та заяви працівників.",
        freeTypes: 88,
        types: [
            makeType(),
            makeType({ code: "hr-trip", name: "Наказ про відрядження" }),
            makeType({ code: "hr-hire", name: "Наказ про прийняття", state: "Exists", existingId: "type-7" }),
            makeType({ code: "hr-aid", name: "Заява на допомогу", state: "Removed" }),
            makeType({ code: "hr-rules", name: "Правила", state: "NameTaken", existingId: "type-8" }),
        ],
        route: { name: "Кадровий наказ", positions: ["Фахівець з персоналу", "Керівник організації"], state: "New" },
        ...changes,
    };
}

/**
 * Opens the page and the preview of the pack.
 * @param preview The plan.
 * @returns The page and the dialog.
 */
async function openPreview(preview: Schemas["DocumentPackPreviewDto"]) {
    mockApi("get", "/api/v1/document-packs", [makePack()]);
    mockApi("get", "/api/v1/document-packs/{id}", preview);
    const page = renderPage(<DocumentPacksPage />, { path: "/admin/document-types/packs" });
    await page.user.click(await screen.findByRole("button", { name: "Переглянути набір «Кадрові документи»" }));
    const dialog = await screen.findByRole("dialog", { name: "Кадрові документи" });
    await within(dialog).findByRole("group", { name: "Види документів" });
    return { ...page, dialog };
}

describe("DocumentPacksPage", () => {
    it("shows what each pack holds and when it was added", async () => {
        mockApi("get", "/api/v1/document-packs", [
            makePack({ installation: { installedAt: "2026-12-20T10:00:00Z", installedBy: "Єременко Євген", version: 1 } }),
            makePack({ id: "education", name: "Освіта", types: ["Навчальний план"] }),
        ]);
        renderPage(<DocumentPacksPage />, { path: "/admin/document-types/packs" });

        const added = (await screen.findByRole("heading", { name: "Кадрові документи" })).closest("section") as HTMLElement;
        expect(within(added).getByText("2 види")).toBeInTheDocument();
        expect(within(added).getByText("Наказ про відпустку, Заява про відпустку")).toBeInTheDocument();
        expect(within(added).getByText(/^Додано .*2026/)).toBeInTheDocument();
        expect(within(added).getByText("Хто додав: Єременко Євген")).toBeInTheDocument();
        const fresh = screen.getByRole("heading", { name: "Освіта" }).closest("section") as HTMLElement;
        expect(within(fresh).queryByText(/^Додано/)).not.toBeInTheDocument();
        expect(screen.getByText(/Це не державні форми/)).toBeInTheDocument();
    });
});

describe("DocumentPackDialog", () => {
    it("ticks what is new, offers what was deleted and leaves the rest alone", async () => {
        const { dialog } = await openPreview(makePreview());

        const fresh = within(dialog).getByRole("checkbox", { name: /^Наказ про відпустку/ });
        expect(fresh).toBeChecked();
        expect(fresh.closest("label")).toHaveTextContent("ПІБ працівника, Перший день");
        expect(fresh.closest("label")).toHaveTextContent(`${new Date().getFullYear()}/000001-к-вп`);
        const existing = within(dialog).getByRole("checkbox", { name: /^Наказ про прийняття/ });
        expect(existing).not.toBeChecked();
        expect(existing).toBeDisabled();
        expect(existing.closest("label")).toHaveTextContent("Уже є у Вашій організації");
        const deleted = within(dialog).getByRole("checkbox", { name: /^Заява на допомогу/ });
        expect(deleted).not.toBeChecked();
        expect(deleted).toBeEnabled();
        expect(within(dialog).getByRole("checkbox", { name: /^Правила/ })).toBeDisabled();
        expect(within(dialog).getByRole("checkbox", { name: /^Кадровий наказ/ })).toBeChecked();
    });

    it("adds what is ticked and links to the created types", async () => {
        const { user, dialog } = await openPreview(makePreview());
        const sent = mockApi("post", "/api/v1/document-packs/{id}/installation", () =>
            json({
                types: [
                    { id: "type-21", name: "Наказ про відпустку" },
                    { id: "type-22", name: "Заява на допомогу" },
                ],
                routeName: null,
                skipped: ["Правила"],
            }),
        );

        await user.click(within(dialog).getByRole("checkbox", { name: /^Наказ про відрядження/ }));
        await user.click(within(dialog).getByRole("checkbox", { name: /^Заява на допомогу/ }));
        await user.click(within(dialog).getByRole("checkbox", { name: /^Кадровий наказ/ }));
        await user.click(within(dialog).getByRole("button", { name: "Додати позначене" }));

        expect(await within(dialog).findByText("Додано 2 види")).toBeInTheDocument();
        expect(sent[0]?.body).toEqual({ codes: ["hr-leave", "hr-aid"], includeRoute: false });
        expect(within(dialog).getByRole("link", { name: "Заява на допомогу" })).toHaveAttribute("href", "/admin/document-types/type-22");
        expect(within(dialog).getByText(/вже з'явилися: Правила/)).toBeInTheDocument();
        expect(within(dialog).queryByText(/Створено базовий маршрут/)).not.toBeInTheDocument();

        await user.click(within(dialog).getByRole("button", { name: "Готово" }));
        await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    });

    it("does not send more types than fit", async () => {
        const { user, dialog } = await openPreview(makePreview({ freeTypes: 1 }));

        expect(within(dialog).getByRole("alert")).toHaveTextContent("Можна додати ще 1, а позначено 2");
        expect(within(dialog).getByRole("button", { name: "Додати позначене" })).toBeDisabled();
        await user.click(within(dialog).getByRole("checkbox", { name: /^Наказ про відрядження/ }));
        expect(within(dialog).queryByRole("alert")).not.toBeInTheDocument();
        expect(within(dialog).getByRole("button", { name: "Додати позначене" })).toBeEnabled();
    });

    it("says why the route is left out and has nothing to add when everything is there", async () => {
        const { dialog } = await openPreview(
            makePreview({
                types: [makeType({ state: "Exists", existingId: "type-1" })],
                route: { name: "Кадровий наказ", positions: ["Керівник організації"], state: "PositionsMissing" },
            }),
        );

        const route = within(dialog).getByRole("checkbox", { name: /^Кадровий наказ/ });
        expect(route).toBeDisabled();
        expect(route.closest("label")).toHaveTextContent("Маршрути налаштуйте під своїх людей");
        expect(within(dialog).getByRole("button", { name: "Додати позначене" })).toBeDisabled();
    });

    it("shows a refusal and keeps the choice open", async () => {
        const { user, dialog } = await openPreview(makePreview());
        mockApi("post", "/api/v1/document-packs/{id}/installation", () =>
            problem(409, "document_pack_changed", "Види документів щойно змінилися."),
        );

        await user.click(within(dialog).getByRole("button", { name: "Додати позначене" }));

        expect(await within(dialog).findByRole("alert")).toHaveTextContent("Види документів щойно змінилися.");
        expect(within(dialog).getByRole("checkbox", { name: /^Наказ про відпустку/ })).toBeChecked();
    });
});
