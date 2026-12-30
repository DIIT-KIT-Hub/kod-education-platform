import { screen, waitFor } from "@testing-library/react";
import { HttpResponse } from "msw";
import { describe, expect, it } from "vitest";
import { navigatedTo, renderPage } from "@/test/render";
import { json, mockApi, problem } from "@/test/server";
import { chooseOption } from "@/test/signing";
import { appealUnits, makeAppealOptions } from "@/features/appeals/testing/helpers";
import { AppealRegistrationPage } from "./AppealRegistrationPage";

/**
 * Opens the form of a registrar who works with one registering unit.
 * @returns The rendered page and the requests it sends.
 */
function renderForm() {
    mockApi("get", "/api/v1/appeals/options", makeAppealOptions({ registrationUnits: appealUnits.slice(0, 1) }));
    const deadlines = mockApi("get", "/api/v1/appeals/deadline", {
        dueOn: "2027-01-10",
        dueAt: "2027-01-10T21:59:59Z",
        lastWorkingDay: "2027-01-08",
        redirectBy: "2026-12-30",
        returnImproperBy: "2027-01-04",
        returnIncompleteBy: "2026-12-30",
        extensionNoticeBy: null,
    });
    mockApi("get", "/api/v1/non-working-days", []);
    const duplicates = mockApi("post", "/api/v1/appeals/duplicate-searches", []);
    const registered = mockApi("post", "/api/v1/appeals", () => json({ id: "appeal-9" }, 201));
    return { deadlines, duplicates, registered, ...renderPage(<AppealRegistrationPage />, { path: "/appeals/new" }) };
}

describe("AppealRegistrationPage", () => {
    it("shows the deadline of the chosen kind and asks again when the terms change", async () => {
        const { user, deadlines } = renderForm();

        expect(await screen.findByText(/^Відповідь потрібно дати до/)).toBeInTheDocument();
        expect(deadlines[0]?.query.get("kind")).toBe("Statement");

        await user.click(screen.getByRole("checkbox", { name: /Не потребує додаткового вивчення/ }));
        await waitFor(() => expect(deadlines.at(-1)?.query.get("isSimple")).toBe("true"));
    });

    it("names the last working day before a deadline on a weekend and the terms of a return", async () => {
        renderForm();

        const note = /^Строк — неділя, 10\.01\.2027\. Останній робочий день перед ним — 08\.01\.2027/;
        expect(await screen.findByText(note)).toBeInTheDocument();
        expect(screen.getByText(/поверніть його до 04\.01\.2027, а якщо бракує даних для рішення — до 30\.12\.2026/)).toBeInTheDocument();
    });

    it("marks a badly drawn up appeal for the return without stopping the registration", async () => {
        const { user, registered } = renderForm();
        await user.type(await screen.findByRole("textbox", { name: "Короткий зміст" }), "Ремонт тротуару");
        await user.type(screen.getByLabelText(/ПІБ заявника/), "Заявник Перший");
        expect(screen.queryByRole("checkbox", { name: /Повернути заявнику/ })).not.toBeInTheDocument();

        await user.click(screen.getByRole("checkbox", { name: "Немає підпису або дати" }));
        await user.click(await screen.findByRole("checkbox", { name: /Повернути заявнику/ }));
        await user.click(screen.getByRole("button", { name: "Зареєструвати звернення" }));

        await waitFor(() => expect(registered[0]?.body).toMatchObject({ returnPlanned: "Improper", previousAppealId: null }));
    });

    it("adapts the fields to the kind and the way", async () => {
        const { user } = renderForm();
        await screen.findByRole("combobox", { name: /Вид звернення/ });
        expect(screen.queryByLabelText(/Час надходження/)).not.toBeInTheDocument();
        expect(screen.queryByLabelText(/Хто переслав/)).not.toBeInTheDocument();

        await user.click(screen.getByRole("combobox", { name: /Вид звернення/ }));
        await user.click(await screen.findByRole("option", { name: "Запит на інформацію" }));
        await user.click(screen.getByRole("combobox", { name: /Спосіб надходження/ }));
        await user.click(await screen.findByRole("option", { name: "Від іншого органу" }));

        expect(await screen.findByLabelText(/Час надходження/)).toBeInTheDocument();
        expect(screen.getByLabelText(/Хто переслав/)).toBeInTheDocument();
        expect(screen.getByRole("checkbox", { name: /Терміновий запит/ })).toBeInTheDocument();
        expect(screen.queryByRole("checkbox", { name: /Не потребує додаткового вивчення/ })).not.toBeInTheDocument();
    });

    it("registers the appeal and opens it", async () => {
        const { user, registered, duplicates } = renderForm();
        await user.type(await screen.findByRole("textbox", { name: "Короткий зміст" }), "Ремонт тротуару");
        await user.type(screen.getByLabelText(/ПІБ заявника/), "Заявник Перший");
        await chooseOption(user, "Тема", "Благоустрій");

        await user.click(screen.getByRole("button", { name: "Зареєструвати звернення" }));

        expect(await navigatedTo()).toBe("/appeals/appeal-9");
        expect(registered[0]?.body).toMatchObject({
            kind: "Statement",
            way: "Post",
            subject: "Ремонт тротуару",
            applicantName: "Заявник Перший",
            topicId: "topic-1",
            registrationUnitId: "unit-1",
            responsibleUnitId: null,
            isAnonymous: false,
            receivedTime: null,
        });
        expect(duplicates.at(-1)?.body).toEqual({ applicantName: "Заявник Перший", subject: "Ремонт тротуару" });
    });

    it("asks nothing about the applicant of an unsigned appeal", async () => {
        const { user, registered } = renderForm();
        await user.type(await screen.findByRole("textbox", { name: "Короткий зміст" }), "Лист без підпису");
        await user.click(screen.getByRole("checkbox", { name: /Звернення без підпису/ }));

        expect(await screen.findByText("Звернення не розглядатиметься")).toBeInTheDocument();
        expect(screen.queryByLabelText(/ПІБ заявника/)).not.toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Зареєструвати звернення" }));

        await waitFor(() => expect(registered[0]?.body).toMatchObject({ isAnonymous: true, applicantName: null, executorId: null }));
    });

    it("sends nothing without the subject and the applicant's name", async () => {
        const { user, registered } = renderForm();
        await user.click(await screen.findByRole("button", { name: "Зареєструвати звернення" }));

        expect(await screen.findByText("Вкажіть короткий зміст звернення.")).toBeInTheDocument();
        expect(registered).toHaveLength(0);
    });

    it("warns about the same appeal of the same applicant and takes it as the previous one", async () => {
        const { user, registered } = renderForm();
        mockApi("post", "/api/v1/appeals/duplicate-searches", [
            { id: "appeal-2", index: "ЗА-2026/2", registeredOn: "2026-11-01", state: "Closed" },
        ]);
        await user.type(await screen.findByRole("textbox", { name: "Короткий зміст" }), "Ремонт тротуару");
        await user.type(screen.getByLabelText(/ПІБ заявника/), "Заявник Перший");
        await user.tab();

        expect(await screen.findByText("Схоже на повторне звернення")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "ЗА-2026/2" })).toHaveAttribute("href", "/appeals/appeal-2");

        await user.click(screen.getByRole("button", { name: "Вказати як попереднє" }));
        await user.click(screen.getByRole("button", { name: "Зареєструвати звернення" }));
        await waitFor(() => expect(registered[0]?.body).toMatchObject({ previousAppealId: "appeal-2", returnPlanned: null }));
    });

    it("says that the appeal may be registered when the answer was lost, and looks for it again (R11-E07)", async () => {
        const { user, duplicates } = renderForm();
        const registered = mockApi("post", "/api/v1/appeals", () => HttpResponse.error());
        await user.type(await screen.findByRole("textbox", { name: "Короткий зміст" }), "Ремонт тротуару");
        await user.type(screen.getByLabelText(/ПІБ заявника/), "Заявник Перший");
        await user.tab();
        await waitFor(() => expect(duplicates).toHaveLength(1));
        mockApi("post", "/api/v1/appeals/duplicate-searches", [
            { id: "appeal-9", index: "ЗА-2026/9", registeredOn: "2026-12-10", state: "Registered" },
        ]);

        await user.click(screen.getByRole("button", { name: "Зареєструвати звернення" }));

        expect(await screen.findByText("Звернення могло вже зареєструватися")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Відкрити перелік звернень" })).toHaveAttribute("href", "/appeals");
        expect(await screen.findByRole("link", { name: "ЗА-2026/9" })).toHaveAttribute("href", "/appeals/appeal-9");
        expect(screen.getByRole("textbox", { name: "Короткий зміст" })).toHaveValue("Ремонт тротуару");
        expect(registered).toHaveLength(1);
    });

    it("says why the server refused and keeps the form", async () => {
        const { user } = renderForm();
        mockApi("post", "/api/v1/appeals", () => problem(400, "appeal_executor", "Ця людина не може бути виконавцем."));
        await user.type(await screen.findByRole("textbox", { name: "Короткий зміст" }), "Ремонт тротуару");
        await user.type(screen.getByLabelText(/ПІБ заявника/), "Заявник Перший");
        await user.click(screen.getByRole("button", { name: "Зареєструвати звернення" }));

        expect(await screen.findByText("Ця людина не може бути виконавцем.")).toBeInTheDocument();
        expect(screen.queryByText("Звернення могло вже зареєструватися")).not.toBeInTheDocument();
        expect(screen.getByRole("textbox", { name: "Короткий зміст" })).toHaveValue("Ремонт тротуару");
    });
});
