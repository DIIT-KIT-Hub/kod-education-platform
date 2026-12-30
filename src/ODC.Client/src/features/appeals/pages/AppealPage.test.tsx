import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { authContextQuery } from "@/shared/session/session";
import { makeAuthContext, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { chooseOption } from "@/test/signing";
import { makeAppeal, makeAppealDocument, makeAppealOptions, makeAppealRow, noAppealRights } from "@/features/appeals/testing/helpers";
import { AppealPage } from "./AppealPage";

/**
 * Types a date and leaves its field, which takes it then.
 * @param field The field.
 * @param day The day, day first.
 */
function typeDate(field: HTMLElement, day: string): void {
    fireEvent.change(field, { target: { value: day } });
    fireEvent.blur(field);
}

/**
 * Opens an appeal.
 * @param appeal The appeal the server answers.
 * @returns The rendered page and the requests for the appeal.
 */
function renderAppeal(appeal: Schemas["AppealDto"]) {
    const calls = mockApi("get", "/api/v1/appeals/{id}", appeal);
    mockApi("get", "/api/v1/appeals/options", makeAppealOptions());
    // Every saved change reads the person's duties again.
    mockApi("get", "/api/v1/auth/context", { ...makeAuthContext(), duties: ["appeals"] });
    return { calls, ...renderPage(<AppealPage />, { path: "/appeals/:id", url: "/appeals/appeal-1" }) };
}

describe("AppealPage", () => {
    it("shows the facts, the applicant, the documents and the history", async () => {
        renderAppeal(
            makeAppeal({ answer: makeAppealDocument(), files: [makeAppealDocument({ id: "document-2", title: null, canOpen: false })] }),
        );

        expect(await screen.findByRole("heading", { level: 1, name: "Ремонт тротуару" })).toBeInTheDocument();
        expect(screen.getAllByText("ЗА-2026/5").length).toBeGreaterThan(0);
        expect(screen.getByText("Заявник Перший")).toBeInTheDocument();
        expect(screen.getByText("Просить полагодити тротуар.")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Відповідь заявнику" })).toHaveAttribute("href", "/documents/document-1");
        expect(screen.getByText("Документ Вам недоступний")).toBeInTheDocument();
        expect(screen.getByText("Звернення зареєстровано")).toBeInTheDocument();
    });

    it("shows ten documents of an appeal at a time", async () => {
        const files = Array.from({ length: 12 }, (_, index) =>
            makeAppealDocument({ id: `file-${index + 1}`, title: `Додаток ${index + 1}` }),
        );
        const { user } = renderAppeal(makeAppeal({ files }));
        expect(await screen.findByRole("link", { name: "Додаток 10" })).toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "Додаток 11" })).not.toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: "Наступна сторінка" }));

        expect(await screen.findByRole("link", { name: "Додаток 12" })).toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "Додаток 1" })).not.toBeInTheDocument();
    });

    it("shows ten steps of the history at a time, the newest first", async () => {
        const timeline = Array.from({ length: 12 }, (_, index) => ({
            id: `action-${index + 1}`,
            kind: "Assigned" as const,
            actor: null,
            at: "2026-12-10T08:00:00Z",
            note: `Крок ${index + 1}`,
            day: null,
        }));
        const { user } = renderAppeal(makeAppeal({ timeline }));
        expect(await screen.findByText("Крок 12")).toBeInTheDocument();
        expect(screen.getByText("Крок 3")).toBeInTheDocument();
        expect(screen.queryByText("Крок 2")).not.toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: "Наступна сторінка" }));

        expect(await screen.findByText("Крок 1")).toBeInTheDocument();
        expect(screen.queryByText("Крок 12")).not.toBeInTheDocument();
    });

    it("offers nothing to a reader and keeps the applicant hidden", async () => {
        renderAppeal(makeAppeal({ rights: noAppealRights, applicant: null, summary: null, isApplicantHidden: true }));

        expect(await screen.findByText("Дані заявника приховано")).toBeInTheDocument();
        for (const name of ["Призначити виконавця", "Закрити звернення", "Продовжити строк", "Обрати документ", "Додати документ"]) {
            expect(screen.queryByRole("button", { name })).not.toBeInTheDocument();
        }
    });

    it("assigns a unit and takes the appeal under control", async () => {
        const assigned = mockApi("put", "/api/v1/appeals/{id}/assignment");
        const { user, calls, queryClient } = renderAppeal(makeAppeal());
        await user.click(await screen.findByRole("button", { name: "Призначити виконавця" }));
        const dialog = within(await screen.findByRole("dialog"));

        await user.click(dialog.getByRole("checkbox", { name: /Взяти на контроль/ }));
        await user.click(dialog.getByRole("button", { name: "Зберегти призначення" }));

        await waitFor(() =>
            expect(assigned[0]?.body).toEqual({ unitId: "unit-2", executorId: null, isControlled: true, note: null, revision: 3 }),
        );
        await waitFor(() => expect(calls.length).toBeGreaterThan(1));
        expect(await screen.findByText("Призначення збережено")).toBeInTheDocument();
        // The appeal may have been the person's own: the menu follows without a reload.
        await waitFor(() => expect(queryClient.getQueryData(authContextQuery.queryKey)?.duties).toEqual(["appeals"]));
    });

    it("closes an appeal without a document only with the way it was answered", async () => {
        const closed = mockApi("post", "/api/v1/appeals/{id}/closing");
        const { user } = renderAppeal(makeAppeal());
        await user.click(await screen.findByRole("button", { name: "Закрити звернення" }));
        const dialog = within(await screen.findByRole("dialog"));
        await chooseOption(user, "Підсумок розгляду", "Надано роз'яснення");
        await user.click(dialog.getByRole("button", { name: "Закрити звернення" }));
        expect(await dialog.findByText("Опишіть, як заявнику надали відповідь.")).toBeInTheDocument();
        expect(closed).toHaveLength(0);

        await user.type(dialog.getByLabelText(/Як надали відповідь/), "Телефоном");
        await user.click(dialog.getByRole("button", { name: "Закрити звернення" }));

        await waitFor(() => expect(closed[0]?.body).toMatchObject({ outcome: "Explained", note: "Телефоном", revision: 3 }));
    });

    it("asks for the time an urgent request was answered or sent on", async () => {
        const closed = mockApi("post", "/api/v1/appeals/{id}/closing");
        const redirected = mockApi("post", "/api/v1/appeals/{id}/redirection");
        const { user } = renderAppeal(makeAppeal({ kind: "InformationRequest", isUrgent: true }));
        await user.click(await screen.findByRole("button", { name: "Закрити звернення" }));
        const closing = within(await screen.findByRole("dialog"));
        await chooseOption(user, "Підсумок розгляду", "Надано роз'яснення");
        await user.type(closing.getByLabelText(/Як надали відповідь/), "Телефоном");
        await user.click(closing.getByRole("button", { name: "Закрити звернення" }));
        expect(await closing.findByText("Вкажіть час відповіді.")).toBeInTheDocument();
        expect(closed).toHaveLength(0);

        fireEvent.change(closing.getByLabelText(/Час відповіді/), { target: { value: "09:30" } });
        await user.click(closing.getByRole("button", { name: "Закрити звернення" }));
        await waitFor(() => expect(closed[0]?.body).toMatchObject({ answeredTime: "09:30:00", revision: 3 }));
        await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());

        await user.click(screen.getByRole("button", { name: "Переслати за належністю" }));
        const sending = within(await screen.findByRole("dialog"));
        await user.type(sending.getByLabelText(/Кому переслано/), "Міська рада");
        await user.type(sending.getByLabelText(/Чому це питання не Ваше/), "Дорога належить місту");
        fireEvent.change(sending.getByLabelText(/Час пересилання/), { target: { value: "10:15" } });
        await user.click(sending.getByRole("button", { name: "Записати пересилання" }));
        await waitFor(() => expect(redirected[0]?.body).toMatchObject({ time: "10:15:00", revision: 3 }));
    });

    it("returns an appeal to the applicant and warns about a late day", async () => {
        const returned = mockApi("post", "/api/v1/appeals/{id}/return");
        // The term has long passed whenever the test runs.
        const rights = { ...makeAppeal().rights, returnImproperBy: "2020-01-11" };
        const { user } = renderAppeal(makeAppeal({ receivedOn: "2020-01-01", rights }));
        await user.click(await screen.findByRole("button", { name: "Повернути заявнику" }));
        const dialog = within(await screen.findByRole("dialog"));
        await chooseOption(user, "Чому повертаєте", "Неправильно оформлене");
        expect(await dialog.findByText(/Строк повернення минув 11\.01\.2020/)).toBeInTheDocument();

        await user.type(dialog.getByLabelText(/Роз'яснення заявнику/), "Додайте адресу");
        await user.click(dialog.getByRole("button", { name: "Записати повернення" }));

        await waitFor(() => expect(returned[0]?.body).toMatchObject({ reason: "Improper", explanation: "Додайте адресу", revision: 3 }));
    });

    it("marks an appeal to return with the term of its reason", async () => {
        const planned = mockApi("put", "/api/v1/appeals/{id}/return-plan");
        const { user } = renderAppeal(makeAppeal());
        await user.click(await screen.findByRole("button", { name: "Позначити для повернення" }));
        const dialog = within(await screen.findByRole("dialog"));
        await user.click(dialog.getByRole("button", { name: "Поставити позначку" }));
        expect(await dialog.findByText("Оберіть, чому повертаєте.")).toBeInTheDocument();
        expect(planned).toHaveLength(0);

        await chooseOption(user, "Чому повертаєте", "Бракує даних для рішення");
        expect(dialog.getByText("Повернути до 14.12.2026")).toBeInTheDocument();
        await user.click(dialog.getByRole("button", { name: "Поставити позначку" }));

        await waitFor(() => expect(planned[0]?.body).toEqual({ reason: "MissingData", revision: 3 }));
        expect(await screen.findByText("Позначку поставлено")).toBeInTheDocument();
        await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    });

    it("brings the deadline closer only within its bounds and with a reason", async () => {
        const shortened = mockApi("post", "/api/v1/appeals/{id}/shortening");
        const rights = { ...makeAppeal().rights, shortenUntil: "2099-01-09" };
        const { user } = renderAppeal(makeAppeal({ dueOn: "2099-01-10", rights }));
        await user.click(await screen.findByRole("button", { name: "Скоротити строк" }));
        const dialog = within(await screen.findByRole("dialog"));
        await user.click(dialog.getByRole("button", { name: "Скоротити строк" }));
        expect(await dialog.findByText("Оберіть новий строк.")).toBeInTheDocument();
        expect(dialog.getByText("Вкажіть причину.")).toBeInTheDocument();

        await user.type(dialog.getByLabelText(/Причина/), "Просить заявник");
        typeDate(dialog.getByLabelText(/Новий строк/), "01.02.2099");
        await user.click(dialog.getByRole("button", { name: "Скоротити строк" }));
        expect(shortened).toHaveLength(0);

        typeDate(dialog.getByLabelText(/Новий строк/), "05.01.2099");
        await user.click(dialog.getByRole("button", { name: "Скоротити строк" }));

        await waitFor(() => expect(shortened[0]?.body).toEqual({ dueOn: "2099-01-05", reason: "Просить заявник", revision: 3 }));
        await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    });

    it("records a late redirection of a complaint and says that it is late", async () => {
        const redirected = mockApi("post", "/api/v1/appeals/{id}/redirection");
        const rights = { ...makeAppeal().rights, redirectBy: "2020-01-06" };
        const { user } = renderAppeal(makeAppeal({ kind: "Complaint", receivedOn: "2020-01-01", rights }));
        await user.click(await screen.findByRole("button", { name: "Переслати за належністю" }));
        const dialog = within(await screen.findByRole("dialog"));
        expect(dialog.getByText(/Скаргу не можна пересилати/)).toBeInTheDocument();
        expect(dialog.getByText(/Переслати звернення можна було до 06\.01\.2020/)).toBeInTheDocument();
        await user.click(dialog.getByRole("button", { name: "Записати пересилання" }));
        expect(await dialog.findByText("Вкажіть, кому переслано звернення.")).toBeInTheDocument();
        expect(dialog.getByText("Поясніть, чому це питання не Ваше.")).toBeInTheDocument();
        expect(redirected).toHaveLength(0);

        await user.type(dialog.getByLabelText(/Кому переслано/), "Міська рада");
        await user.type(dialog.getByLabelText(/Чому це питання не Ваше/), "Дорога належить місту");
        typeDate(dialog.getByLabelText(/День пересилання/), "03.01.2020");
        typeDate(dialog.getByLabelText(/Коли повідомили заявника/), "04.01.2020");
        expect(dialog.queryByText(/Переслати звернення можна було/)).not.toBeInTheDocument();
        await user.click(dialog.getByRole("button", { name: "Записати пересилання" }));

        await waitFor(() =>
            expect(redirected[0]?.body).toEqual({
                addressee: "Міська рада",
                day: "2020-01-03",
                time: null,
                informedOn: "2020-01-04",
                note: "Дорога належить місту",
                revision: 3,
            }),
        );
    });

    it("takes the mark of a return off", async () => {
        const planned = mockApi("put", "/api/v1/appeals/{id}/return-plan");
        const { user } = renderAppeal(makeAppeal({ return: { reason: "Improper", returnBy: "2026-12-19", returnedOn: null } }));
        expect(await screen.findByText("19.12.2026, Неправильно оформлене")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Зняти позначку про повернення" }));

        await waitFor(() => expect(planned[0]?.body).toEqual({ reason: null, revision: 3 }));
    });

    it("offers neither a return nor a refusal to consider of a request, and explains a missed notice", async () => {
        const rights = { ...makeAppeal().rights, extensionNoticeBy: "2020-01-08" };
        const { user } = renderAppeal(makeAppeal({ kind: "InformationRequest", receivedOn: "2020-01-01", rights }));
        await user.click(await screen.findByRole("button", { name: "Продовжити строк" }));

        const dialog = within(await screen.findByRole("dialog"));
        expect(dialog.getByText("Повідомити про продовження можна було до 08.01.2020")).toBeInTheDocument();
        expect(dialog.getByLabelText(/Коли надіслали письмове повідомлення/)).toBeInTheDocument();
        for (const name of ["Повернути заявнику", "Скоротити строк", "Не розглядати звернення"]) {
            expect(screen.queryByRole("button", { name, hidden: true })).not.toBeInTheDocument();
        }
    });

    it("sets a repeated appeal aside after the previous one is chosen", async () => {
        const setAside = mockApi("post", "/api/v1/appeals/{id}/set-aside");
        const searches = mockApi("post", "/api/v1/appeals/searches", {
            items: [makeAppealRow(), makeAppealRow({ id: "appeal-2", index: "ЗА-2026/2", state: "Closed" })],
            page: 1,
            pageSize: 10,
            totalCount: 2,
        });
        const { user } = renderAppeal(makeAppeal());
        await user.click(await screen.findByRole("button", { name: "Не розглядати звернення" }));
        const dialog = within(await screen.findByRole("dialog"));
        await user.type(dialog.getByLabelText(/Хто вирішив/), "Директор");
        await user.type(dialog.getByLabelText(/Пояснення/), "На це питання вже відповіли");
        await user.click(dialog.getByRole("button", { name: "Записати рішення" }));
        expect(await dialog.findByText("Оберіть попереднє звернення, на яке вже відповіли.")).toBeInTheDocument();
        expect(setAside).toHaveLength(0);

        await user.type(dialog.getByRole("searchbox"), "тротуар");
        await user.click(await dialog.findByRole("button", { name: /ЗА-2026\/2/ }));
        expect(searches.at(-1)?.body).toMatchObject({ view: "All", state: "Closed", search: "тротуар" });
        await user.click(dialog.getByRole("button", { name: "Записати рішення" }));

        await waitFor(() =>
            expect(setAside[0]?.body).toMatchObject({
                reason: "Repeated",
                previousAppealId: "appeal-2",
                decidedBy: "Директор",
                revision: 3,
            }),
        );
    });

    it("chooses the answer among the documents", async () => {
        const linked = mockApi("put", "/api/v1/appeals/{id}/answer");
        const searches = mockApi("get", "/api/v1/documents", {
            items: [{ id: "document-5", title: "Відповідь про тротуар", registrationNumber: "2026/000020", status: "Draft" }],
            page: 1,
            pageSize: 10,
            totalCount: 1,
        });
        const { user } = renderAppeal(makeAppeal());
        await user.click(await screen.findByRole("button", { name: "Обрати документ" }));
        const dialog = within(await screen.findByRole("dialog"));
        await user.type(dialog.getByRole("searchbox"), "тротуар");
        await user.click(await dialog.findByRole("button", { name: /Відповідь про тротуар/ }));
        await user.click(dialog.getByRole("button", { name: "Обрати документ" }));

        await waitFor(() => expect(linked[0]?.body).toEqual({ documentId: "document-5", revision: 3 }));
        expect(searches[0]?.query.get("Search")).toBe("тротуар");
    });

    it("erases the applicant's data only after a question", async () => {
        const erased = mockApi("post", "/api/v1/appeals/{id}/erasure");
        const { user } = renderAppeal(makeAppeal({ state: "Closed", outcome: "Satisfied", rights: { ...noAppealRights, canErase: true } }));
        await user.click(await screen.findByRole("button", { name: "Видалити персональні дані" }));
        const dialog = within(await screen.findByRole("dialog", { name: "Видалити персональні дані?" }));
        expect(erased).toHaveLength(0);

        await user.click(dialog.getByRole("button", { name: "Видалити персональні дані" }));

        await waitFor(() => expect(erased[0]?.body).toEqual({ revision: 3 }));
    });

    it("reads the appeal again when somebody else changed it", async () => {
        mockApi("post", "/api/v1/appeals/{id}/reopening", () => problem(409, "concurrency", "Звернення змінили. Перегляньте його знову."));
        const { user, calls } = renderAppeal(
            makeAppeal({ state: "Closed", outcome: "Satisfied", rights: { ...noAppealRights, canReopen: true } }),
        );
        await user.click(await screen.findByRole("button", { name: "Повернути до роботи" }));
        const dialog = within(await screen.findByRole("dialog"));
        await user.type(dialog.getByLabelText(/Причина/), "Нові обставини");
        await user.click(dialog.getByRole("button", { name: "Повернути до роботи" }));

        expect(await screen.findByText("Звернення змінили. Перегляньте його знову.")).toBeInTheDocument();
        await waitFor(() => expect(calls.length).toBeGreaterThan(1));
        await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    });

    it("says so when the appeal is not there", async () => {
        mockApi("get", "/api/v1/appeals/{id}", () => problem(404, "not_found"));
        renderPage(<AppealPage />, { path: "/appeals/:id", url: "/appeals/appeal-1" });

        expect(await screen.findByText("Звернення не знайдено")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "До звернень громадян" })).toHaveAttribute("href", "/appeals");
    });

    it("extends the deadline of an appeal within its bounds, with who decided it and why", async () => {
        const extended = mockApi("post", "/api/v1/appeals/{id}/extension");
        const { user } = renderAppeal(makeAppeal());
        await user.click(await screen.findByRole("button", { name: "Продовжити строк" }));
        const dialog = within(await screen.findByRole("dialog", { name: "Продовжити строк розгляду?" }));

        await user.click(dialog.getByRole("button", { name: "Продовжити строк" }));
        for (const problem of ["Вкажіть, хто вирішив продовжити строк.", "Оберіть новий строк.", "Вкажіть причину."]) {
            expect(await dialog.findByText(problem)).toBeInTheDocument();
        }
        typeDate(dialog.getByLabelText(/^Новий строк/), "31.03.2027");
        // The field takes no day out of its bounds.
        expect(dialog.getByText("Оберіть новий строк.")).toBeInTheDocument();
        expect(extended).toHaveLength(0);

        typeDate(dialog.getByLabelText(/^Новий строк/), "20.01.2027");
        typeDate(dialog.getByLabelText(/^Коли повідомили заявника/), "10.12.2026");
        await user.type(dialog.getByLabelText(/^Хто вирішив продовжити/), "Директор Коваль Ірина");
        await user.type(dialog.getByLabelText(/^Причина/), "Чекаємо на експертизу");
        await user.click(dialog.getByRole("button", { name: "Продовжити строк" }));

        expect(await screen.findByText("Строк продовжено")).toBeInTheDocument();
        expect(extended[0]?.body).toEqual({
            dueOn: "2027-01-20",
            reason: "Чекаємо на експертизу",
            informedOn: "2026-12-10",
            ground: null,
            decidedBy: "Директор Коваль Ірина",
            revision: 3,
        });
    });

    it("extends the deadline of a request only on a ground of the law", async () => {
        const extended = mockApi("post", "/api/v1/appeals/{id}/extension");
        const appeal = makeAppeal({ kind: "InformationRequest" });
        const { user } = renderAppeal({ ...appeal, rights: { ...appeal.rights, extensionNoticeBy: "2026-12-16" } });
        await user.click(await screen.findByRole("button", { name: "Продовжити строк" }));
        const dialog = within(await screen.findByRole("dialog", { name: "Продовжити строк розгляду?" }));

        await user.click(dialog.getByRole("button", { name: "Продовжити строк" }));
        expect(await dialog.findByText("Оберіть підставу.")).toBeInTheDocument();
        expect(dialog.getByText("Поясніть, чому потрібно більше часу.")).toBeInTheDocument();
        expect(dialog.queryByLabelText(/^Хто вирішив продовжити/)).not.toBeInTheDocument();

        await user.click(dialog.getByRole("combobox", { name: /^Підстава/ }));
        await user.click((await dialog.findAllByRole("option"))[0] as HTMLElement);
        typeDate(dialog.getByLabelText(/^Новий строк/), "20.01.2027");
        typeDate(dialog.getByLabelText(/^Коли надіслали письмове повідомлення/), "15.12.2026");
        await user.type(dialog.getByLabelText(/^Чому так/), "Багато сторінок");
        await user.click(dialog.getByRole("button", { name: "Продовжити строк" }));

        await waitFor(() => expect(extended).toHaveLength(1));
        expect(extended[0]?.body).toMatchObject({ ground: "LargeVolume", decidedBy: null, informedOn: "2026-12-15" });
    });

    it("takes the answer off the appeal", async () => {
        const removed = mockApi("delete", "/api/v1/appeals/{id}/answer");
        const { user } = renderAppeal(makeAppeal({ answer: makeAppealDocument() }));
        await user.click(await screen.findByRole("button", { name: "Прибрати документ «Відповідь заявнику»" }));

        expect(await screen.findByText("Документ-відповідь прибрано")).toBeInTheDocument();
        expect(removed[0]?.query.get("revision")).toBe("3");
    });

    it("takes a document off the appeal only after a question", async () => {
        const removed = mockApi("delete", "/api/v1/appeals/{id}/files/{documentId}");
        const { user } = renderAppeal(makeAppeal({ files: [makeAppealDocument({ id: "file-7", title: "Скан листа" })] }));
        const remove = await screen.findByRole("button", { name: "Прибрати документ «Скан листа»" });
        await user.click(remove);
        const question = (await screen.findByRole("heading", { name: "Прибрати документ зі звернення?" })).closest("dialog");
        await user.click(within(question as HTMLElement).getByRole("button", { name: "Скасувати" }));
        expect(removed).toHaveLength(0);

        await user.click(remove);
        const again = (await screen.findByRole("heading", { name: "Прибрати документ зі звернення?" })).closest("dialog");
        await user.click(within(again as HTMLElement).getByRole("button", { name: "Прибрати документ" }));

        expect(await screen.findByText("Документ прибрано зі звернення")).toBeInTheDocument();
        expect(removed[0]?.path).toBe("/api/v1/appeals/appeal-1/files/file-7");
    });
});
