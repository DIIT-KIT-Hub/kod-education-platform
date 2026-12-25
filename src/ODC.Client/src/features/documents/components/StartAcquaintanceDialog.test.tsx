import { screen, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, json, problem } from "@/test/server";
import { StartAcquaintanceDialog } from "./StartAcquaintanceDialog";

/** What the search finds. */
const options: Schemas["RecipientOptionDto"][] = [
    { kind: "Unit", id: "unit-1", roleId: null, name: "Відділ кадрів", detail: null },
    { kind: "Position", id: "unit-1", roleId: "role-1", name: "Керівник відділу кадрів", detail: null },
    { kind: "Person", id: "user-2", roleId: null, name: "Коваленко Марія", detail: "Інженер" },
];

/** The label of the search. */
const search = "Кого ознайомити";

/**
 * Shows the window with a server that finds {@link options}.
 * @param count The numbers the choice comes to.
 * @returns The page, the recorded calls and what the window told.
 */
function show(count: Partial<Schemas["AcquaintanceCountDto"]> = {}) {
    const onClose = vi.fn();
    mockApi("get", "/api/v1/acquaintance-recipients", options);
    const counts = mockApi("post", "/api/v1/documents/{id}/acquaintance/recipient-counts", {
        count: 12,
        acknowledged: 0,
        withoutAccess: 0,
        limit: 2000,
        ...count,
    });
    return { ...renderPage(<StartAcquaintanceDialog documentId="doc-1" open onClose={onClose} />), counts, onClose };
}

describe("StartAcquaintanceDialog", () => {
    it("counts the people of the choice and starts the round with it", async () => {
        const started = mockApi("post", "/api/v1/documents/{id}/acquaintance/rounds", () => json({ id: "round-1" }, 201));
        const { user, counts, onClose } = show({ acknowledged: 3 });
        const send = await screen.findByRole("button", { name: "Надіслати на ознайомлення" });
        expect(send).toBeDisabled();

        await user.type(screen.getByLabelText(search), "кадр");
        await user.click(await screen.findByRole("button", { name: /^Відділ кадрів/ }));
        expect(await screen.findByText("Буде запрошено працівників: 12")).toBeInTheDocument();
        expect(screen.getByText("Уже ознайомилися з цим файлом: 3")).toBeInTheDocument();

        await user.click(screen.getByRole("checkbox", { name: "Разом із підпорядкованими: Відділ кадрів" }));
        await waitFor(() => expect(counts).toHaveLength(2));
        await user.type(screen.getByLabelText(/^Примітка/), "Прочитайте до кінця тижня");
        await waitFor(() => expect(send).toBeEnabled());
        await user.click(send);

        await waitFor(() => expect(onClose).toHaveBeenCalled());
        expect(started[0]?.body).toEqual({
            recipients: [{ kind: "Unit", id: "unit-1", roleId: null, withSubUnits: false }],
            dueDay: null,
            note: "Прочитайте до кінця тижня",
            requiresSignature: false,
        });
    });

    it("counts again when the acknowledgement is to be signed", async () => {
        const { user, counts } = show();
        await user.type(await screen.findByLabelText(search), "ков");
        await user.click(await screen.findByRole("button", { name: /^Коваленко Марія/ }));
        await screen.findByText("Буде запрошено працівників: 12");
        await user.click(screen.getByRole("checkbox", { name: /Ознайомлення під підпис/ }));

        await waitFor(() => expect(counts).toHaveLength(2));
        expect(counts[1]?.body).toMatchObject({ requiresSignature: true });
    });

    it("sends nothing to more people than one round takes", async () => {
        const { user } = show({ count: 2400 });
        await user.type(await screen.findByLabelText(search), "кадр");
        await user.click(await screen.findByRole("button", { name: /^Відділ кадрів/ }));

        expect(await screen.findByText(/За один раз можна запросити не більше/)).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Надіслати на ознайомлення" })).toBeDisabled();
    });

    it("keeps the choice when the server refuses", async () => {
        mockApi(
            "post",
            "/api/v1/documents/{id}/acquaintance/rounds",
            problem(409, "acquaintance_not_completed", "Документ ще не завершено."),
        );
        const { user, onClose } = show();
        await user.type(await screen.findByLabelText(search), "кадр");
        await user.click(await screen.findByRole("button", { name: /^Відділ кадрів/ }));
        await screen.findByText("Буде запрошено працівників: 12");
        await user.click(screen.getByRole("button", { name: "Надіслати на ознайомлення" }));

        expect(await screen.findByText("Документ ще не завершено.")).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Прибрати: Відділ кадрів" })).toBeInTheDocument();
        expect(onClose).not.toHaveBeenCalled();
    });
});
