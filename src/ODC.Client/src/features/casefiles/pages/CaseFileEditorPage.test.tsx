import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { navigatedTo, renderPage } from "@/test/render";
import { json, mockApi, problem } from "@/test/server";
import { makeCase } from "@/features/casefiles/testing/helpers";
import { CaseFileEditorPage } from "./CaseFileEditorPage";

/** The units the person keeps the cases of. */
const units = [
    { id: "unit-0", name: "Міністерство", code: "A", isOrganization: true, depth: 0 },
    { id: "unit-1", name: "Відділ кадрів", code: "A-HR", isOrganization: false, depth: 1 },
];

/**
 * Renders the form of a new case.
 * @returns The rendered page.
 */
function renderNew() {
    mockApi("get", "/api/v1/case-files/units", units);
    return renderPage(<CaseFileEditorPage />, { path: "/case-files/new" });
}

describe("CaseFileEditorPage", () => {
    it("adds a case with its retention period", async () => {
        const created = mockApi("post", "/api/v1/case-files", () => json({ id: "case-9" }, 201));
        const { user } = renderNew();

        await user.clear(await screen.findByRole("textbox", { name: /^Рік/ }));
        await user.type(screen.getByRole("textbox", { name: /^Рік/ }), "2026");
        await user.type(screen.getByRole("textbox", { name: /^Індекс/ }), "02-01");
        await user.type(screen.getByRole("textbox", { name: /^Заголовок/ }), "Листування");
        await user.click(screen.getByRole("combobox", { name: /^Підрозділ/ }));
        await user.click(await screen.findByRole("option", { name: /Відділ кадрів/ }));
        await user.click(screen.getByRole("button", { name: "Зберегти справу" }));

        expect(await navigatedTo()).toBe("/case-files/case-9");
        expect(created[0]?.body).toEqual({
            year: 2026,
            index: "02-01",
            title: "Листування",
            organizationUnitId: "unit-1",
            retentionKind: "Years",
            retentionYears: 5,
            scheduleReference: null,
            notes: null,
        });
    });

    it("names what is missing and sends nothing", async () => {
        const created = mockApi("post", "/api/v1/case-files", 201);
        const { user } = renderNew();

        await user.clear(await screen.findByRole("textbox", { name: /^Кількість років/ }));
        await user.type(screen.getByRole("textbox", { name: /^Кількість років/ }), "90");
        await user.click(screen.getByRole("button", { name: "Зберегти справу" }));

        expect(await screen.findByText("Вкажіть індекс справи.")).toBeInTheDocument();
        expect(screen.getByText("Вкажіть заголовок справи.")).toBeInTheDocument();
        expect(screen.getByText("Оберіть підрозділ.")).toBeInTheDocument();
        expect(created).toHaveLength(0);
    });

    it("shows a taken index at its field", async () => {
        mockApi("get", "/api/v1/case-files/{id}", makeCase());
        mockApi("get", "/api/v1/case-files/units", units);
        const saved = mockApi("put", "/api/v1/case-files/{id}", () => problem(409, "casefile_index_taken", "Такий індекс уже є."));
        const { user } = renderPage(<CaseFileEditorPage />, { path: "/case-files/:id/edit", url: "/case-files/case-1/edit" });

        expect(await screen.findByRole("textbox", { name: /^Рік/ })).toHaveAttribute("readonly");
        await user.click(screen.getByRole("button", { name: "Зберегти справу" }));

        expect(await screen.findByText("Такий індекс уже є.")).toBeInTheDocument();
        expect(screen.getByRole("textbox", { name: /^Індекс/ })).toHaveAttribute("aria-invalid", "true");
        expect(saved[0]?.body).toMatchObject({ revision: "1" });
    });

    it("offers the newer version of a case somebody else changed meanwhile (R11-F04)", async () => {
        let answer = makeCase();
        mockApi("get", "/api/v1/case-files/{id}", () => Response.json(answer));
        mockApi("get", "/api/v1/case-files/units", units);
        const saved = mockApi("put", "/api/v1/case-files/{id}", () => problem(409, "concurrency", "Справу вже змінено."));
        const { user } = renderPage(<CaseFileEditorPage />, { path: "/case-files/:id/edit", url: "/case-files/case-1/edit" });
        const index = await screen.findByRole("textbox", { name: /^Індекс/ });
        await user.type(index, "-А");
        await user.click(screen.getByRole("button", { name: "Зберегти справу" }));

        const load = await screen.findByRole("button", { name: "Завантажити актуальну версію" });
        expect(index).toHaveValue(`${makeCase().index}-А`);
        answer = makeCase({ index: "99-99", revision: "2" });
        await user.click(load);
        await user.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Завантажити актуальну версію" }));

        await waitFor(() => expect(screen.getByRole("textbox", { name: /^Індекс/ })).toHaveValue("99-99"));
        await user.click(screen.getByRole("button", { name: "Зберегти справу" }));
        await waitFor(() => expect(saved).toHaveLength(2));
        expect(saved[1]?.body).toMatchObject({ index: "99-99", revision: "2" });
    });
});
