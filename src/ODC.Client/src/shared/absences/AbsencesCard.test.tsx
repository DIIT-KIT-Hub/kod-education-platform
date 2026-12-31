import { screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { kyivDay } from "@/shared/i18n/format";
import { makeUserRef, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { AbsencesCard } from "./AbsencesCard";

/** An absence that lasts. */
const current: Schemas["AbsenceDto"] = {
    id: "a-1",
    member: makeUserRef({ id: "me", fullName: "Шевченко Тарас" }),
    substitute: makeUserRef({ id: "u-2", fullName: "Коваленко Марія" }),
    startsOn: "2026-12-01",
    endsOn: "2027-01-10",
    note: "Відпустка",
    isCurrent: true,
};

describe("AbsencesCard", () => {
    it("lets nobody name a substitute for a person with more rights and says who does", async () => {
        mockApi("get", "/api/v1/members/{memberId}/absences", { absences: [], standsInFor: [], canRecord: false });
        renderPage(<AbsencesCard memberId="u-9" own={false} />);

        expect(await screen.findByText(/має більше прав, ніж Ви/)).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Записати відсутність" })).not.toBeInTheDocument();
    });

    it("offers no end of an absence they could not record again (R1-F03)", async () => {
        mockApi("get", "/api/v1/members/{memberId}/absences", { absences: [current], standsInFor: [], canRecord: false });
        renderPage(<AbsencesCard memberId="u-9" own={false} />);

        expect(await screen.findByText("Заступник: Коваленко Марія")).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: /^Завершити відсутність/ })).not.toBeInTheDocument();
    });

    it("lists the absences, whom the person stands in for, and ends one after a question", async () => {
        mockApi("get", "/api/v1/members/{memberId}/absences", {
            canRecord: true,
            absences: [current],
            standsInFor: [
                { ...current, id: "a-2", member: makeUserRef({ id: "u-3", fullName: "Бондар Олег" }), note: null, isCurrent: false },
            ],
        });
        const ended = mockApi("delete", "/api/v1/members/{memberId}/absences/{id}");
        const { user } = renderPage(<AbsencesCard memberId="me" own />);

        expect(await screen.findByText("Заступник: Коваленко Марія")).toBeInTheDocument();
        expect(screen.getByRole("heading", { name: "Ви заміщуєте" })).toBeInTheDocument();
        expect(screen.getByText("Бондар Олег")).toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: /^Завершити відсутність/ }));
        await user.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Завершити відсутність" }));
        await waitFor(() => expect(ended).toHaveLength(1));
        expect(ended[0]?.path).toBe("/api/v1/members/me/absences/a-1");
    });

    it("shows ten absences at a time, and ten of those the person stands in for", async () => {
        const many = Array.from({ length: 11 }, (_, index) => ({ ...current, id: `a-${index}`, note: `Запис ${index + 1}` }));
        mockApi("get", "/api/v1/members/{memberId}/absences", {
            canRecord: true,
            absences: many,
            standsInFor: many.map((absence, index) => ({
                ...absence,
                member: makeUserRef({ id: `u-${index}`, fullName: `Колега ${index + 1}` }),
            })),
        });
        const { user } = renderPage(<AbsencesCard memberId="me" own />);

        expect(await screen.findByText("Запис 10")).toBeInTheDocument();
        expect(screen.queryByText("Запис 11")).not.toBeInTheDocument();
        expect(screen.queryByText("Колега 11")).not.toBeInTheDocument();

        const [planned, others] = screen.getAllByRole("button", { name: "Наступна сторінка" });
        await user.click(planned as HTMLElement);
        expect(screen.getByText("Запис 11")).toBeInTheDocument();
        expect(screen.queryByText("Колега 11")).not.toBeInTheDocument();
        await user.click(others as HTMLElement);
        expect(screen.getByText("Колега 11")).toBeInTheDocument();
    });

    it("asks for the days and the substitute, and shows why the server refused", async () => {
        mockApi("get", "/api/v1/members/{memberId}/absences", { absences: [], standsInFor: [], canRecord: true });
        mockApi("get", "/api/v1/members/{memberId}/absences/substitutes", [
            { id: "u-2", fullName: "Коваленко Марія", email: "m@example.com", position: "Юрист", photoId: null },
        ]);
        const recorded = mockApi("post", "/api/v1/members/{memberId}/absences", () =>
            problem(409, "substitute_absent", "Обраний заступник сам відсутній у ці дні."),
        );
        const { user } = renderPage(<AbsencesCard memberId="me" own />);
        await user.click(await screen.findByRole("button", { name: "Записати відсутність" }));
        const dialog = await screen.findByRole("dialog");
        await user.click(within(dialog).getByRole("button", { name: "Записати" }));

        expect(await within(dialog).findByText("Оберіть перший день.")).toBeInTheDocument();
        expect(within(dialog).getByText("Оберіть, хто заступатиме.")).toBeInTheDocument();
        expect(recorded).toHaveLength(0);

        const [year, month, day] = kyivDay(new Date()).split("-");
        const today = `${day}.${month}.${year}`;
        await user.type(within(dialog).getByRole("textbox", { name: /Перший день/ }), today);
        await user.type(within(dialog).getByRole("textbox", { name: /Останній день/ }), today);
        await user.type(within(dialog).getByRole("searchbox"), "Кова");
        await user.click(await within(dialog).findByRole("button", { name: /Коваленко Марія/ }));
        await user.click(within(dialog).getByRole("button", { name: "Записати" }));

        expect(await screen.findByText("Обраний заступник сам відсутній у ці дні.")).toBeInTheDocument();
        expect(recorded[0]?.body).toMatchObject({ substituteId: "u-2", startsOn: `${year}-${month}-${day}`, note: null });
    });

    it("is left out for somebody the administrator does not manage", async () => {
        const calls = mockApi("get", "/api/v1/members/{memberId}/absences", () => problem(404, "not_found"));
        renderPage(<AbsencesCard memberId="u-9" own={false} />);

        await waitFor(() => expect(calls.length).toBeGreaterThan(0));
        await waitFor(() => expect(screen.queryByText("Відсутність і заступник")).not.toBeInTheDocument());
    });
});
