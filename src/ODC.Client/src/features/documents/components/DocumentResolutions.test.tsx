import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makePage, makeUserRef, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { chooseOption } from "@/test/signing";
import { answerQuestion, makeAwaitingRow } from "@/features/documents/testing/helpers";
import { makeAssignee, makeResolution, userId } from "@/features/documents/testing/resolutions";
import { DocumentResolutions } from "./DocumentResolutions";

/**
 * Shows the section with these resolutions.
 * @param items The resolutions.
 * @param canCreate Whether the user may give one.
 * @returns The rendered section and the requests for the list.
 */
function renderSection(items: Schemas["ResolutionDto"][], canCreate = false) {
    const calls = mockApi("get", "/api/v1/documents/{id}/resolutions", { items, canCreate, requiresSignature: false });
    return { calls, ...renderPage(<DocumentResolutions documentId="doc-1" />) };
}

/**
 * A person the search finds.
 * @param id The identifier.
 * @param fullName The name.
 * @returns The person.
 */
function makeFound(id: string, fullName: string): Schemas["UserLookupItemDto"] {
    return { id, fullName, email: `${id}@example.com`, position: "Інженер", photoId: null };
}

describe("DocumentResolutions", () => {
    it("shows nothing without resolutions to whoever may not give one", async () => {
        const { calls } = renderSection([]);

        await waitFor(() => expect(calls).toHaveLength(1));
        await waitFor(() => expect(screen.queryByText("Доручення")).not.toBeInTheDocument());
    });

    it("asks the server to leave out of the search the document itself and what the report already names", async () => {
        const rows = [makeAwaitingRow("doc-2", { title: "Кошторис" }), makeAwaitingRow("doc-3", { title: "Кошторис на зиму" })];
        const searched = mockApi("get", "/api/v1/documents", ({ query }) =>
            Response.json(makePage(rows.filter(({ id }) => !query.getAll("Exclude").includes(id)))),
        );
        const { user } = renderSection([
            makeResolution({
                assignees: [makeAssignee({ person: makeUserRef({ id: userId, fullName: "Шевченко Тарас" }), canReport: true })],
            }),
        ]);

        await user.click(await screen.findByRole("button", { name: "Відзвітувати" }));
        await user.type(screen.getByRole("searchbox"), "Кошторис{Enter}");
        await user.click(within(await screen.findByRole("list", { name: "Знайдені документи" })).getAllByRole("button")[0] as HTMLElement);
        expect(searched.at(-1)?.query.getAll("Exclude")).toEqual(["doc-1"]);

        await user.type(screen.getByRole("searchbox"), "Кошторис{Enter}");
        await waitFor(() => expect(searched.at(-1)?.query.getAll("Exclude")).toEqual(["doc-1", "doc-2"]));
        const left = await screen.findByRole("list", { name: "Знайдені документи" });
        await waitFor(() => expect(within(left).getAllByRole("button")).toHaveLength(1));
    });

    it("shows the tree with its people, reports, days and no actions for a reader", async () => {
        renderSection([
            makeResolution({
                dueOn: "2020-01-12",
                dueAt: "2020-01-12T21:59:59Z",
                isControlled: true,
                dueChanges: [
                    {
                        previousDueOn: null,
                        dueOn: "2020-01-12",
                        reason: "Чекаємо на рахунок",
                        by: makeUserRef(),
                        changedAt: "2020-01-08T10:00:00Z",
                    },
                ],
            }),
            makeResolution({
                id: "res-2",
                parentId: "res-1",
                level: 1,
                text: "Зібрати ціни",
                author: makeUserRef({ id: "user-2", fullName: "Бондар Олег" }),
                assignees: [
                    makeAssignee({
                        person: makeUserRef({ id: "user-3", fullName: "Шевчук Петро" }),
                        state: "Reported",
                        reportText: "Ціни зібрано",
                        reportedAt: "2027-01-10T09:00:00Z",
                        answers: [{ documentId: "doc-7", registrationNumber: "2027/0007", title: "Таблиця цін" }],
                    }),
                ],
            }),
        ]);

        const main = await screen.findByRole("article", { name: "Доручення, автор: Коваленко Марія" });
        expect(within(main).getByText(/^Прострочено на/)).toBeInTheDocument();
        expect(within(main).getByText("На контролі")).toBeInTheDocument();
        expect(within(main).getByText("Строк змінено: без строку → 12.01.2020. Причина: Чекаємо на рахунок")).toBeInTheDocument();
        const part = screen.getByRole("article", { name: "Доручення, автор: Бондар Олег" });
        expect(part.closest("ul")?.closest("li")).toContainElement(main);
        expect(within(part).getByText("Ціни зібрано")).toBeInTheDocument();
        expect(within(part).getByRole("link", { name: "Таблиця цін" })).toHaveAttribute("href", "/documents/doc-7");
        expect(screen.queryByRole("button")).not.toBeInTheDocument();
    });

    it("shows ten of the first level at once and opens the page a link leads to", async () => {
        const items = Array.from({ length: 12 }, (_, index) => makeResolution({ id: `res-${index}`, text: `Завдання ${index}` }));
        const below = makeResolution({ id: "res-below", parentId: "res-11", level: 1, text: "Частина завдання" });
        mockApi("get", "/api/v1/documents/{id}/resolutions", { items: [...items, below], canCreate: false, requiresSignature: false });
        const { user } = renderPage(<DocumentResolutions documentId="doc-1" />, {
            path: "/documents/:id",
            url: "/documents/doc-1#resolution-res-below",
        });

        expect(await screen.findByText("Частина завдання")).toBeInTheDocument();
        expect(screen.getByText("Завдання 11")).toBeInTheDocument();
        expect(screen.queryByText("Завдання 0")).not.toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Попередня сторінка" }));
        expect(screen.getByText("Завдання 0")).toBeInTheDocument();
        expect(screen.getAllByRole("article")).toHaveLength(10);
    });

    it("gives a resolution: the first person is responsible, the next one helps", async () => {
        mockApi("get", "/api/v1/resolutions/people", [
            makeFound("user-2", "Бондар Олег"),
            makeFound("user-3", "Бондар Петро"),
            makeFound(userId, "Бондар Тарас"),
        ]);
        const created = mockApi("post", "/api/v1/documents/{id}/resolutions", { id: "res-9" });
        const { user } = renderSection([], true);

        await user.click(await screen.findByRole("button", { name: "Дати доручення" }));
        const dialog = within(await screen.findByRole("dialog"));
        await user.click(dialog.getByRole("button", { name: "Дати доручення" }));
        expect(await dialog.findByText("Напишіть, що потрібно зробити.")).toBeInTheDocument();
        expect(dialog.getByText("Додайте хоча б одну людину.")).toBeInTheDocument();
        expect(created).toHaveLength(0);

        await user.type(dialog.getByRole("textbox", { name: /Що потрібно зробити/ }), "Підготувати кошторис");
        await user.type(dialog.getByRole("searchbox"), "Бонд{Enter}");
        await user.click(await dialog.findByRole("button", { name: /Бондар Олег/ }));
        await user.type(dialog.getByRole("searchbox"), "Бонд{Enter}");
        await user.click(await dialog.findByRole("button", { name: /Бондар Петро/ }));
        // Nobody asks themselves.
        expect(dialog.queryByText("Бондар Тарас")).not.toBeInTheDocument();
        await chooseOption(user, "Роль у дорученні: Бондар Петро", "До відома");
        await user.click(dialog.getByRole("checkbox", { name: /Взяти на контроль/ }));
        await user.click(dialog.getByRole("button", { name: "Дати доручення" }));

        expect(await screen.findByText("Доручення надіслано виконавцям")).toBeInTheDocument();
        expect(created[0]?.body).toEqual({
            text: "Підготувати кошторис",
            dueOn: null,
            isControlled: true,
            assignees: [
                { userId: "user-2", part: "Responsible" },
                { userId: "user-3", part: "ForInformation" },
            ],
        });
    });

    it("makes the former responsible person a co-executor when another one is chosen", async () => {
        const changed = mockApi("put", "/api/v1/resolutions/{id}/assignees", 204);
        const { user } = renderSection([
            makeResolution({
                canChange: true,
                assignees: [
                    makeAssignee(),
                    makeAssignee({ person: makeUserRef({ id: "user-3", fullName: "Шевчук Петро" }), part: "CoExecutor" }),
                ],
            }),
        ]);

        await user.click(await screen.findByRole("button", { name: "Змінити виконавців" }));
        await chooseOption(user, "Роль у дорученні: Шевчук Петро", "Відповідальний(а)");
        await user.click(screen.getByRole("button", { name: "Зберегти виконавців" }));

        expect(await screen.findByText("Виконавців змінено")).toBeInTheDocument();
        expect(changed[0]?.body).toEqual({
            revision: 3,
            assignees: [
                { userId: "user-2", part: "CoExecutor" },
                { userId: "user-3", part: "Responsible" },
            ],
        });
    });

    it("keeps whoever has reported in their part", async () => {
        const { user } = renderSection([makeResolution({ canChange: true, assignees: [makeAssignee({ state: "Reported" })] })]);

        await user.click(await screen.findByRole("button", { name: "Змінити виконавців" }));

        expect(await screen.findByRole("combobox", { name: "Роль у дорученні: Бондар Олег" })).toBeDisabled();
        expect(screen.getByRole("button", { name: "Прибрати з доручення: Бондар Олег" })).toBeDisabled();
    });

    it("sends a report again after the resolution has changed, and keeps what was written", async () => {
        let revision = 3;
        mockApi("get", "/api/v1/documents/{id}/resolutions", () =>
            Response.json({
                canCreate: false,
                requiresSignature: false,
                items: [
                    makeResolution({
                        revision,
                        assignees: [makeAssignee({ person: makeUserRef({ id: userId, fullName: "Шевченко Тарас" }), canReport: true })],
                    }),
                ],
            }),
        );
        const sent = mockApi("post", "/api/v1/resolutions/{id}/reports", () => {
            if (revision === 3) {
                revision = 4;
                return problem(409, "concurrency", "Доручення щойно змінили.");
            }

            return new Response(null, { status: 204 });
        });
        const { user } = renderPage(<DocumentResolutions documentId="doc-1" />);

        await user.click(await screen.findByRole("button", { name: "Відзвітувати" }));
        await user.type(screen.getByRole("textbox", { name: /Що зроблено/ }), "Кошторис готовий");
        await user.click(screen.getByRole("button", { name: "Надіслати звіт" }));
        expect(await screen.findByText("Доручення щойно змінили.")).toBeInTheDocument();
        expect(screen.getByRole("textbox", { name: /Що зроблено/ })).toHaveValue("Кошторис готовий");

        await waitFor(() => expect(screen.getByRole("button", { name: "Надіслати звіт" })).toBeEnabled());
        await user.click(screen.getByRole("button", { name: "Надіслати звіт" }));
        expect(await screen.findByText("Звіт надіслано")).toBeInTheDocument();
        expect(sent.map((call) => (call.body as Schemas["ResolutionReportRequestDto"]).revision)).toEqual([3, 4]);
        expect(sent[1]?.body).toEqual({ userId, text: "Кошторис готовий", documentIds: [], revision: 4 });
    });

    it("says for whom a substitute reports", async () => {
        const { user } = renderSection([makeResolution({ assignees: [makeAssignee({ canReport: true })] })]);

        await user.click(await screen.findByRole("button", { name: "Відзвітувати за: Бондар Олег" }));

        expect(await screen.findByText(/^Ви звітуєте замість відсутньої людини: Бондар Олег/)).toBeInTheDocument();
    });

    it("accepts the report of the responsible person after a question", async () => {
        const accepted = mockApi("post", "/api/v1/resolutions/{id}/reports/{userId}/acceptance", 204);
        const { user } = renderSection([
            makeResolution({ canDecide: true, assignees: [makeAssignee({ state: "Reported", reportText: "Готово" })] }),
        ]);

        await user.click(await screen.findByRole("button", { name: "Прийняти звіт" }));
        expect(accepted).toHaveLength(0);
        await answerQuestion(user, "Прийняти звіт");

        expect(await screen.findByText("Доручення виконано")).toBeInTheDocument();
        expect(accepted[0]?.path).toBe("/api/v1/resolutions/res-1/reports/user-2/acceptance");
        expect(accepted[0]?.body).toEqual({ revision: 3 });
    });

    it("returns a report only with a reason", async () => {
        const returned = mockApi("post", "/api/v1/resolutions/{id}/reports/{userId}/return", 204);
        const { user } = renderSection([
            makeResolution({ canDecide: true, assignees: [makeAssignee({ state: "Reported", reportText: "Готово" })] }),
        ]);

        await user.click(await screen.findByRole("button", { name: "Повернути звіт" }));
        const dialog = within(await screen.findByRole("dialog"));
        await user.click(dialog.getByRole("button", { name: "Повернути звіт" }));
        expect(await dialog.findByText("Вкажіть, що потрібно доробити.")).toBeInTheDocument();
        await user.type(dialog.getByRole("textbox", { name: /Що потрібно доробити/ }), "Додайте суми");
        await user.click(dialog.getByRole("button", { name: "Повернути звіт" }));

        expect(await screen.findByText("Звіт повернуто")).toBeInTheDocument();
        expect(returned[0]?.body).toEqual({ reason: "Додайте суми", revision: 3 });
    });

    it("takes a resolution off control only with a reason", async () => {
        const changed = mockApi("put", "/api/v1/resolutions/{id}/control", 204);
        const { user } = renderSection([makeResolution({ canChange: true, isControlled: true })]);

        await user.click(await screen.findByRole("button", { name: "Зняти з контролю" }));
        const dialog = within(await screen.findByRole("dialog"));
        await user.click(dialog.getByRole("button", { name: "Зняти з контролю" }));
        expect(await dialog.findByText("Вкажіть, чому контроль більше не потрібен.")).toBeInTheDocument();
        expect(changed).toHaveLength(0);
        await user.type(dialog.getByRole("textbox", { name: /Причина/ }), "Питання вирішено");
        await user.click(dialog.getByRole("button", { name: "Зняти з контролю" }));

        expect(await screen.findByText("Доручення знято з контролю")).toBeInTheDocument();
        expect(changed[0]?.body).toEqual({ isControlled: false, reason: "Питання вирішено", revision: 3 });
    });

    it("moves the last day by working days and shows the day they end on", async () => {
        mockApi("get", "/api/v1/resolutions/due-day", { day: "2027-01-12" });
        const moved = mockApi("put", "/api/v1/resolutions/{id}/due", 204);
        const { user } = renderSection([makeResolution({ canChange: true })]);

        await user.click(await screen.findByRole("button", { name: "Встановити строк" }));
        const dialog = within(await screen.findByRole("dialog"));
        await user.click(dialog.getByRole("radio", { name: "Робочі дні" }));
        await user.type(dialog.getByRole("textbox", { name: /Кількість робочих днів/ }), "3");
        expect(await dialog.findByText("Останній день: 12.01.2027.")).toBeInTheDocument();
        await user.type(dialog.getByRole("textbox", { name: /Причина/ }), "Чекаємо на лист");
        await user.click(dialog.getByRole("button", { name: "Зберегти строк" }));

        expect(await screen.findByText("Строк доручення змінено")).toBeInTheDocument();
        expect(moved[0]?.body).toEqual({ day: null, workingDays: 3, reason: "Чекаємо на лист", revision: 3 });
    });

    it("takes a resolution under control and cancels it", async () => {
        const controlled = mockApi("put", "/api/v1/resolutions/{id}/control", 204);
        const cancelled = mockApi("post", "/api/v1/resolutions/{id}/cancellation", 204);
        const { user } = renderSection([makeResolution({ canChange: true })]);

        await user.click(await screen.findByRole("button", { name: "Взяти на контроль" }));
        expect(await screen.findByText("Доручення взято на контроль")).toBeInTheDocument();
        expect(controlled[0]?.body).toEqual({ isControlled: true, revision: 3 });

        await user.click(screen.getByRole("button", { name: "Скасувати доручення" }));
        await answerQuestion(user, "Скасувати доручення");
        expect(await screen.findByText("Доручення скасовано")).toBeInTheDocument();
        expect(cancelled[0]?.body).toEqual({ reason: null, revision: 3 });
    });
});
