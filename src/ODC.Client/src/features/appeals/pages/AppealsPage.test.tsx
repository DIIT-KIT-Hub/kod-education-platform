import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makePage, type Schemas } from "@/test/factories";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { chooseOption } from "@/test/signing";
import { makeAppealOptions, makeAppealRow, makeExecutor } from "@/features/appeals/testing/helpers";
import { AppealsPage } from "./AppealsPage";

/**
 * Opens the register.
 * @param url The address.
 * @returns The rendered page.
 */
function renderRegister(url = "/appeals") {
    return renderPage(<AppealsPage />, { path: "/appeals", url });
}

describe("AppealsPage", () => {
    it("lists the appeals in work and leads to each", async () => {
        mockApi("get", "/api/v1/appeals/options", makeAppealOptions());
        const calls = mockApi("post", "/api/v1/appeals/searches", makePage([makeAppealRow()]));
        renderRegister();

        const table = within(await screen.findByRole("table", { name: "У роботі" }));
        expect(table.getByRole("link", { name: "Ремонт тротуару" })).toHaveAttribute("href", "/appeals/appeal-1");
        expect(table.getByText("Заявник Перший")).toBeInTheDocument();
        expect(calls[0]?.body).toMatchObject({ view: "InWork", page: 1 });
        expect(screen.getByRole("link", { name: "У роботі" })).toHaveAttribute("aria-current", "page");
        expect(await screen.findByRole("link", { name: "Зареєструвати звернення" })).toHaveAttribute("href", "/appeals/new");
        expect(screen.getByRole("link", { name: "Звіт" })).toHaveAttribute("href", "/appeals/report");
    });

    it("opens an appeal by a press anywhere in its row, which holds one link", async () => {
        mockApi("get", "/api/v1/appeals/options", makeAppealOptions());
        const executor = { id: "user-7", fullName: "Мельник Олег Іванович", photoId: null };
        mockApi("post", "/api/v1/appeals/searches", makePage([makeAppealRow({ executor, isControlled: true })]));
        const { user } = renderRegister();
        const table = within(await screen.findByRole("table", { name: "У роботі" }));
        expect(table.getAllByRole("link")).toHaveLength(1);
        expect(table.getByText("На контролі")).toBeInTheDocument();

        await user.click(table.getByText("Мельник Олег Іванович"));

        expect(await navigatedTo()).toBe("/appeals/appeal-1");
    });

    it("asks for the appeals of the chosen tab and filters them", async () => {
        mockApi("get", "/api/v1/appeals/options", makeAppealOptions());
        const calls = mockApi("post", "/api/v1/appeals/searches", makePage([makeAppealRow({ isOverdue: true })]));
        const { user } = renderRegister("/appeals?view=Overdue&page=2");
        await screen.findByRole("table", { name: "Прострочені" });

        await chooseOption(user, "Вид звернення", "Скарга");

        await waitFor(() => expect(calls.at(-1)?.body).toMatchObject({ view: "Overdue", kind: "Complaint", page: 1 }));
    });

    it("asks the server for ten rows in the order of the pressed heading and keeps the filters", async () => {
        mockApi("get", "/api/v1/appeals/options", makeAppealOptions());
        const calls = mockApi("post", "/api/v1/appeals/searches", makePage([makeAppealRow()]));
        const { user } = renderRegister("/appeals?view=All&kind=Complaint&page=2");
        const table = within(await screen.findByRole("table", { name: "Усі" }));
        expect(calls[0]?.body).toMatchObject({ page: 2, pageSize: 10 });
        expect(calls[0]?.body).not.toHaveProperty("sortBy");

        await user.click(table.getByRole("button", { name: "Заявник" }));
        await waitFor(() =>
            expect(calls.at(-1)?.body).toMatchObject({ view: "All", kind: "Complaint", page: 1, sortBy: "applicant", descending: false }),
        );
        await user.click(table.getByRole("button", { name: "Заявник" }));
        await waitFor(() => expect(calls.at(-1)?.body).toMatchObject({ sortBy: "applicant", descending: true }));

        for (const [heading, sortBy] of [
            ["Звернення", "subject"],
            ["Статус", "state"],
            ["Строк", "due"],
            ["Виконавець", "executor"],
        ] as const) {
            await user.click(table.getByRole("button", { name: heading }));
            await waitFor(() => expect(calls.at(-1)?.body).toMatchObject({ sortBy }));
        }
    });

    it("keeps the dates behind the button of the filters and shows them as chips", async () => {
        mockApi("get", "/api/v1/appeals/options", makeAppealOptions());
        const calls = mockApi("post", "/api/v1/appeals/searches", makePage([makeAppealRow()]));
        const { user } = renderRegister("/appeals?view=All&kind=Complaint&from=2026-11-01&to=2026-12-01");
        await screen.findByRole("table", { name: "Усі" });
        expect(calls[0]?.body).toMatchObject({ registeredFrom: "2026-11-01", registeredTo: "2026-12-01" });
        expect(screen.queryByRole("group", { name: "Зареєстровано" })).not.toBeInTheDocument();

        // The kind stands in the row and shows its value itself: the button counts only what is behind it.
        await user.click(screen.getByRole("button", { name: "Фільтри (2)" }));
        const range = within(screen.getByRole("group", { name: "Зареєстровано" }));
        expect(range.getByRole("textbox", { name: "Зареєстровано від" })).toHaveValue("01.11.2026");
        expect(range.getByRole("textbox", { name: "Зареєстровано до" })).toHaveValue("01.12.2026");

        await user.click(screen.getByRole("button", { name: "Прибрати фільтр: Зареєстровано від: 01.11.2026" }));

        await waitFor(() => expect(calls.at(-1)?.body).not.toHaveProperty("registeredFrom"));
        expect(calls.at(-1)?.body).toMatchObject({ view: "All", kind: "Complaint", registeredTo: "2026-12-01" });
    });

    it("leaves out a date of the address that is no date", async () => {
        mockApi("get", "/api/v1/appeals/options", makeAppealOptions());
        const calls = mockApi("post", "/api/v1/appeals/searches", makePage([makeAppealRow()]));
        renderRegister("/appeals?view=All&from=yesterday");

        expect(await screen.findByRole("table", { name: "Усі" })).toBeInTheDocument();
        expect(calls[0]?.body).not.toHaveProperty("registeredFrom");
        expect(screen.getByRole("button", { name: "Фільтри" })).toBeInTheDocument();
    });

    it("never names an applicant who is hidden, erased or unknown", async () => {
        mockApi("get", "/api/v1/appeals/options", makeAppealOptions());
        mockApi(
            "post",
            "/api/v1/appeals/searches",
            makePage([
                makeAppealRow({ id: "appeal-1", applicantName: null, isApplicantHidden: true }),
                makeAppealRow({ id: "appeal-2", applicantName: null, isErased: true }),
                makeAppealRow({ id: "appeal-3", applicantName: null, isAnonymous: true }),
            ]),
        );
        renderRegister("/appeals?view=All");

        expect(await screen.findByText("Дані заявника приховано")).toBeInTheDocument();
        expect(screen.getByText("Заявник (дані видалено)")).toBeInTheDocument();
        expect(screen.getByText("Без підпису")).toBeInTheDocument();
    });

    it("offers neither the registration nor the report to an executor", async () => {
        const options = mockApi("get", "/api/v1/appeals/options", makeAppealOptions({ canManage: false, canReport: false }));
        mockApi("post", "/api/v1/appeals/searches", makePage<Schemas["AppealListItemDto"]>([]));
        renderRegister();

        expect(await screen.findByText("Звернень немає")).toBeInTheDocument();
        await waitFor(() => expect(options).toHaveLength(1));
        expect(screen.queryByRole("link", { name: "Зареєструвати звернення" })).not.toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "Звіт" })).not.toBeInTheDocument();
        // All they are shown is theirs already.
        expect(screen.queryByRole("button", { name: "Лише мої" })).not.toBeInTheDocument();
    });

    it("narrows the register to the reader's own appeals", async () => {
        mockApi("get", "/api/v1/appeals/options", makeAppealOptions({ canManage: false }));
        const calls = mockApi("post", "/api/v1/appeals/searches", makePage([makeAppealRow()]));
        const { user } = renderRegister("/appeals?view=All&page=2");
        const mine = await screen.findByRole("button", { name: "Лише мої" });
        expect(mine).toHaveAttribute("aria-pressed", "false");
        expect(calls[0]?.body).not.toHaveProperty("isMine");

        await user.click(mine);
        await waitFor(() => expect(calls.at(-1)?.body).toMatchObject({ view: "All", isMine: true, page: 1 }));
        expect(screen.getByRole("button", { name: "Лише мої" })).toHaveAttribute("aria-pressed", "true");

        await user.click(screen.getByRole("button", { name: "Скинути все" }));
        await waitFor(() => expect(screen.getByRole("button", { name: "Лише мої" })).toHaveAttribute("aria-pressed", "false"));
    });

    it("lets a manager look at the appeals of one executor", async () => {
        mockApi("get", "/api/v1/appeals/options", makeAppealOptions());
        const people = mockApi("get", "/api/v1/appeals/people", [makeExecutor()]);
        const calls = mockApi("post", "/api/v1/appeals/searches", makePage([makeAppealRow()]));
        const { user } = renderRegister("/appeals?view=All");
        await screen.findByRole("link", { name: "Зареєструвати звернення" });

        await user.click(screen.getByRole("button", { name: "Фільтри" }));
        await user.type(screen.getByRole("searchbox", { name: "Виконавець" }), "Мел");
        await user.click(await screen.findByRole("button", { name: /Мельник Олег Іванович/ }));

        expect(people).not.toHaveLength(0);
        await waitFor(() => expect(calls.at(-1)?.body).toMatchObject({ view: "All", executorId: "user-7", page: 1 }));

        await user.click(screen.getByRole("button", { name: "Прибрати фільтр: Виконавець: Мельник Олег Іванович" }));
        await waitFor(() => expect(screen.getByRole("button", { name: "Фільтри" })).toBeInTheDocument());
    });

    it("names the executor of the address by their appeal in the list", async () => {
        mockApi("get", "/api/v1/appeals/options", makeAppealOptions());
        const executor = { id: "user-7", fullName: "Мельник Олег Іванович", photoId: null };
        const calls = mockApi("post", "/api/v1/appeals/searches", makePage([makeAppealRow({ executor })]));
        renderRegister("/appeals?view=All&executor=user-7");

        expect(await screen.findByRole("button", { name: "Прибрати фільтр: Виконавець: Мельник Олег Іванович" })).toBeInTheDocument();
        expect(calls[0]?.body).toMatchObject({ executorId: "user-7" });
    });

    it("offers the search of executors only to a manager", async () => {
        mockApi("get", "/api/v1/appeals/options", makeAppealOptions({ canManage: false }));
        mockApi("post", "/api/v1/appeals/searches", makePage([makeAppealRow()]));
        const { user } = renderRegister();
        // The report comes with the same answer as the rights of the reader.
        await screen.findByRole("link", { name: "Звіт" });

        await user.click(screen.getByRole("button", { name: "Фільтри" }));

        expect(await screen.findByRole("combobox", { name: "Відповідальний підрозділ" })).toBeInTheDocument();
        expect(screen.queryByRole("searchbox", { name: "Виконавець" })).not.toBeInTheDocument();
    });

    it("takes the filters off when nothing is found", async () => {
        mockApi("get", "/api/v1/appeals/options", makeAppealOptions());
        const calls = mockApi("post", "/api/v1/appeals/searches", makePage<Schemas["AppealListItemDto"]>([]));
        const { user } = renderRegister("/appeals?view=All&state=Closed");

        const empty = (await screen.findByText("Звернень не знайдено")).parentElement as HTMLElement;
        await user.click(within(empty).getByRole("button", { name: "Скинути фільтри" }));

        await waitFor(() => expect(calls.at(-1)?.body).not.toHaveProperty("state"));
        expect(calls.at(-1)?.body).toMatchObject({ view: "All" });
    });

    it("narrows the register by the text, the status, the topic, the unit and the days", async () => {
        mockApi("get", "/api/v1/appeals/options", makeAppealOptions());
        const calls = mockApi("post", "/api/v1/appeals/searches", makePage([makeAppealRow()]));
        const { user } = renderRegister("/appeals?view=All");
        await screen.findByRole("table", { name: "Усі" });

        await user.type(screen.getByRole("searchbox", { name: "Індекс, зміст, заявник" }), "тротуар");
        await waitFor(() => expect(calls.at(-1)?.body).toMatchObject({ search: "тротуар" }));
        await chooseOption(user, "Статус звернення", "Зареєстровано");
        await waitFor(() => expect(calls.at(-1)?.body).toMatchObject({ state: "Registered" }));
        await user.click(screen.getByRole("button", { name: /^Фільтри/ }));
        await chooseOption(user, "Тема", "Благоустрій");
        await waitFor(() => expect(calls.at(-1)?.body).toMatchObject({ topicId: "topic-1" }));
        await chooseOption(user, "Відповідальний підрозділ", /Відділ благоустрою/);
        await waitFor(() => expect(calls.at(-1)?.body).toMatchObject({ unitId: "unit-2" }));
        for (const [label, day] of [
            ["Зареєстровано від", "01.12.2026"],
            ["Зареєстровано до", "31.12.2026"],
        ] as const) {
            const field = screen.getByRole("textbox", { name: label });
            fireEvent.change(field, { target: { value: day } });
            fireEvent.blur(field);
        }

        await waitFor(() =>
            expect(calls.at(-1)?.body).toMatchObject({
                view: "All",
                search: "тротуар",
                state: "Registered",
                topicId: "topic-1",
                unitId: "unit-2",
                registeredFrom: "2026-12-01",
                registeredTo: "2026-12-31",
            }),
        );
    });
});
