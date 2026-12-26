import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { makePage, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { chooseOption } from "@/test/signing";
import { makeAppealOptions, makeAppealRow } from "@/features/appeals/testing/helpers";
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

    it("asks for the appeals of the chosen tab and filters them", async () => {
        mockApi("get", "/api/v1/appeals/options", makeAppealOptions());
        const calls = mockApi("post", "/api/v1/appeals/searches", makePage([makeAppealRow({ isOverdue: true })]));
        const { user } = renderRegister("/appeals?view=Overdue&page=2");
        await screen.findByRole("table", { name: "Прострочені" });

        await chooseOption(user, "Вид звернення", "Скарга");

        await waitFor(() => expect(calls.at(-1)?.body).toMatchObject({ view: "Overdue", kind: "Complaint", page: 1 }));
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
});
