import { screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it } from "vitest";
import { Permissions } from "@/shared/session/session";
import { makeField, makePage, makeUser, makeUserRef, type Schemas } from "@/test/factories";
import { makeJob } from "@/test/jobs";
import { navigatedTo, renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { chooseOption } from "@/test/signing";
import {
    dealId,
    guest,
    makeDeal,
    makeDealDocument,
    makeDealMember,
    makeEvent,
    makeOffer,
    mockDeal,
} from "@/features/deals/testing/helpers";
import { DealPage } from "./DealPage";

/** What a member without any permission sees of the deal. */
const memberDeal = makeDeal({ canLead: false, myRole: "Member", revision: null });

/**
 * Renders the deal; its chat is only named.
 * @param tab The section.
 * @param user The signed-in user (with every permission by default).
 * @returns The rendered page.
 */
function renderDeal(tab?: string, user?: Schemas["CurrentUserResponseDto"]) {
    return renderPage(<DealPage discussion={(chatId) => <p>Чат {chatId}</p>} />, {
        path: "/deals/:id",
        url: `/deals/${dealId}${tab ? `?tab=${tab}` : ""}`,
        ...(user ? { user } : {}),
    });
}

/**
 * The open dialog with the given title.
 * @param title The title.
 * @returns Queries inside the dialog.
 */
async function dialog(title: string) {
    const heading = await screen.findByRole("heading", { name: title });
    return within(heading.closest("dialog") as HTMLElement);
}

beforeEach(() => {
    const units = [{ id: "unit-1", name: "Відділ закупівель", code: "ZAK", isOrganization: false, depth: 1 }];
    mockApi("get", "/api/v1/deal-rooms/units", units);
    mockApi("get", "/api/v1/documents/author-units", units);
});

describe("DealPage", () => {
    it("shows the sections with their numbers and the actions of its lead", async () => {
        mockDeal({ documents: [makeDealDocument()], members: [makeDealMember(), makeDealMember({ user: guest, isGuest: true })] });
        renderDeal();

        expect(await screen.findByRole("heading", { level: 1, name: "Постачання обладнання" })).toBeInTheDocument();
        expect(await screen.findByRole("link", { name: "Документи (1)" })).toBeInTheDocument();
        expect(await screen.findByRole("link", { name: "Учасники (2)" })).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Обговорення" })).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Закрити угоду" })).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Змінити" })).toBeInTheDocument();
        expect(await screen.findByRole("button", { name: "Додати документ" })).toBeInTheDocument();
    });

    it("gives a member no action of a lead", async () => {
        mockDeal({
            deal: memberDeal,
            documents: [makeDealDocument({ status: "Signed", canRemove: false, canShowDraft: false })],
            hiddenCount: 2,
        });
        renderDeal(undefined, makeUser({ permissions: [] }));

        expect(await screen.findByRole("link", { name: "Договір постачання" })).toHaveAttribute("href", "/documents/doc-1");
        expect(screen.getByText(/Ще 2 документи Вам не видно/)).toBeInTheDocument();
        for (const name of ["Закрити угоду", "Змінити", "Додати документ", "Дії"]) {
            expect(screen.queryByRole("button", { name })).not.toBeInTheDocument();
        }

        expect(await screen.findByRole("button", { name: "Запропонувати файл" })).toBeInTheDocument();
    });

    it("keeps a closed deal for reading and lets its lead reopen or archive it", async () => {
        mockDeal({ deal: makeDeal({ state: "Closed" }), documents: [makeDealDocument({ canRemove: false })], canOffer: false });
        renderDeal();

        expect(await screen.findByText("Документи й листування можна читати, але не можна додати нові.")).toBeInTheDocument();
        expect(await screen.findByRole("link", { name: "Договір постачання" })).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Відкрити знову" })).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Перенести до архіву" })).toBeInTheDocument();
        for (const name of ["Додати документ", "Запропонувати файл", "Дії", "Змінити"]) {
            expect(screen.queryByRole("button", { name })).not.toBeInTheDocument();
        }
    });

    it("closes the deal as it was shown, after a confirmation", async () => {
        mockDeal();
        const states = mockApi("put", "/api/v1/deal-rooms/{id}/state", 204);
        const { user } = renderDeal();

        await user.click(await screen.findByRole("button", { name: "Закрити угоду" }));
        expect(states).toHaveLength(0);
        await user.click((await dialog("Закрити угоду?")).getByRole("button", { name: "Закрити угоду" }));
        await waitFor(() => expect(states[0]?.body).toEqual({ state: "Closed", revision: "r1" }));
    });

    it("says that the deal is not there for whoever is not in it", async () => {
        mockApi("get", "/api/v1/deal-rooms/{id}", () => problem(404, "not_found", "Угоду не знайдено."));
        renderDeal();

        expect(await screen.findByText("Угоду не знайдено")).toBeInTheDocument();
    });

    it("has the discussion only for whoever is in the chat", async () => {
        mockDeal();
        const shown = renderDeal("discussion");
        expect(await screen.findByText("Чат chat-1")).toBeInTheDocument();
        shown.unmount();

        mockDeal({ deal: makeDeal({ chatId: null, myRole: null }) });
        renderDeal("discussion");
        expect(await screen.findByText("Документів ще немає")).toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "Обговорення" })).not.toBeInTheDocument();
    });
});

describe("the form of a deal", () => {
    it("keeps what was typed when the deal changed elsewhere", async () => {
        mockDeal();
        const saves = mockApi("put", "/api/v1/deal-rooms/{id}", () => problem(409, "concurrency", "Угоду щойно змінили."));
        const { user } = renderDeal();

        await user.click(await screen.findByRole("button", { name: "Змінити" }));
        const form = await dialog("Змінити угоду");
        await user.type(form.getByRole("textbox", { name: /Назва угоди/ }), " 2027");
        await user.click(form.getByRole("button", { name: "Зберегти зміни" }));

        expect(await form.findByText("Угоду змінено в іншому місці")).toBeInTheDocument();
        expect(form.getByRole("textbox", { name: /Назва угоди/ })).toHaveValue("Постачання обладнання 2027");
        expect(saves[0]?.body).toEqual({
            name: "Постачання обладнання 2027",
            description: "Договір, специфікація та акти",
            counterpartyIds: ["cp-1"],
            revision: "r1",
        });
    });
});

describe("the documents of a deal", () => {
    it("adds a found draft and shows it only when asked to", async () => {
        mockDeal();
        mockApi("get", "/api/v1/deal-rooms/{id}/document-candidates", [
            { documentId: "doc-5", registrationNumber: "2026/000005", title: "Акт", status: "Draft", createdAt: "2026-12-01T09:00:00Z" },
        ]);
        const added = mockApi("post", "/api/v1/deal-rooms/{id}/documents", 204);
        const { user } = renderDeal();

        await user.click(await screen.findByRole("button", { name: "Додати документ" }));
        const form = await dialog("Додати документ до угоди");
        await user.type(form.getByRole("searchbox"), "Акт{Enter}");
        await user.click(await form.findByRole("button", { name: /Акт/ }));
        expect(form.getByRole("checkbox", { name: /Показати чернетку/ })).not.toBeChecked();
        await user.click(form.getByRole("button", { name: "Додати документ" }));

        await waitFor(() => expect(added[0]?.body).toEqual({ documentId: "doc-5", showsDraft: false }));
    });

    it("shows a draft after a confirmation and moves a document past the hidden ones", async () => {
        mockDeal({ documents: [makeDealDocument(), makeDealDocument({ documentId: "doc-2", title: "Специфікація", position: 3 })] });
        const changes = mockApi("put", "/api/v1/deal-rooms/{id}/documents/{documentId}", 204);
        const { user } = renderDeal();

        const sheet = (await screen.findByRole("link", { name: "Договір постачання" })).closest("li") as HTMLElement;
        await user.click(within(sheet).getByRole("button", { name: "Дії" }));
        await user.click(await screen.findByRole("menuitem", { name: /Показати чернетку/ }));
        await user.click((await dialog("Показати чернетку учасникам?")).getByRole("button", { name: "Показати чернетку" }));
        await waitFor(() => expect(changes[0]?.body).toEqual({ showsDraft: true }));

        await waitFor(() => expect(within(sheet).getByRole("button", { name: "Дії" })).not.toHaveAttribute("aria-disabled", "true"));
        await user.click(within(sheet).getByRole("button", { name: "Дії" }));
        await user.click(await screen.findByRole("menuitem", { name: /Перемістити нижче/ }));
        await waitFor(() => expect(changes[1]?.body).toEqual({ position: 3 }));
    });
});

describe("the offered files", () => {
    it("offers a file and refuses a type the cabinet does not take", async () => {
        mockDeal({ deal: memberDeal });
        const offered = mockApi("post", "/api/v1/deal-rooms/{id}/offers", { id: "offer-2" });
        const { user } = renderDeal(undefined, makeUser({ permissions: [] }));

        await user.click(await screen.findByRole("button", { name: "Запропонувати файл" }));
        const form = await dialog("Запропонувати файл");
        const input = document.querySelector<HTMLInputElement>("dialog[open] input[type=file]") as HTMLInputElement;
        await user.upload(input, new File([], "empty.pdf"));
        expect(await form.findByText("Файл порожній. Оберіть інший.")).toBeInTheDocument();

        await user.upload(input, new File(["%PDF-1.7"], "Специфікація.pdf", { type: "application/pdf" }));
        await user.click(form.getByRole("button", { name: "Запропонувати файл" }));
        expect(await screen.findByText("Файл запропоновано")).toBeInTheDocument();
        expect(offered).toHaveLength(1);
    });

    it("tells why the server did not take a file", async () => {
        mockDeal({ deal: memberDeal });
        mockApi("post", "/api/v1/deal-rooms/{id}/offers", () => problem(400, "file_infected", "У файлі знайдено шкідливу програму."));
        const { user } = renderDeal(undefined, makeUser({ permissions: [] }));

        await user.click(await screen.findByRole("button", { name: "Запропонувати файл" }));
        const form = await dialog("Запропонувати файл");
        await user.upload(
            document.querySelector<HTMLInputElement>("dialog[open] input[type=file]") as HTMLInputElement,
            new File(["%PDF-1.7"], "a.pdf"),
        );
        await user.click(form.getByRole("button", { name: "Запропонувати файл" }));
        expect(await screen.findByText("У файлі знайдено шкідливу програму.")).toBeInTheDocument();
        expect(form.getByRole("button", { name: "Запропонувати файл" })).toBeInTheDocument();
    });

    it("accepts a file only with the required fields of the chosen type and leads to the draft", async () => {
        mockDeal({ offers: [makeOffer()] });
        mockApi("get", "/api/v1/document-types", [
            {
                id: "type-1",
                name: "Договір",
                description: null,
                isActive: true,
                defaultRouteId: null,
                fields: [makeField({ key: "place", label: "Місце", isRequired: true })],
                numberedAt: null,
                isContract: false,
            },
        ]);
        const accepted = mockApi("post", "/api/v1/deal-rooms/{id}/offers/{offerId}/acceptance", { id: "doc-7" });
        const { user } = renderDeal();

        expect(await screen.findByText("Файлів на розгляд: 1")).toBeInTheDocument();
        await user.click(await screen.findByRole("button", { name: "Прийняти" }));
        const form = await dialog("Прийняти файл?");
        expect(form.getByRole("textbox", { name: /Назва документа/ })).toHaveValue("Специфікація");
        await waitFor(() => expect(form.getByRole("combobox", { name: /Підрозділ/ })).toHaveTextContent("Відділ закупівель"));
        await user.click(form.getByRole("button", { name: "Прийняти файл" }));
        expect(await form.findByText("Оберіть вид документа.")).toBeInTheDocument();

        await chooseOption(user, "Вид документа", "Договір");
        await user.click(form.getByRole("button", { name: "Прийняти файл" }));
        expect(accepted).toHaveLength(0);

        await user.type(form.getByRole("textbox", { name: /Місце/ }), "Київ");
        await user.click(form.getByRole("button", { name: "Прийняти файл" }));
        await user.click(await screen.findByRole("button", { name: "Відкрити чернетку" }));
        expect(await navigatedTo()).toBe("/documents/doc-7");
        expect(accepted[0]?.body).toEqual({
            title: "Специфікація",
            typeId: "type-1",
            organizationUnitId: "unit-1",
            fields: [{ key: "place", value: "Київ" }],
        });
    });

    it("declines a file with a reason only", async () => {
        mockDeal({ offers: [makeOffer({ canAccept: false })] });
        const declined = mockApi("post", "/api/v1/deal-rooms/{id}/offers/{offerId}/refusal", 204);
        const { user } = renderDeal();

        await user.click(await screen.findByRole("button", { name: "Відхилити" }));
        expect(screen.queryByRole("button", { name: "Прийняти" })).not.toBeInTheDocument();
        const form = await dialog("Відхилити файл?");
        await user.click(form.getByRole("button", { name: "Відхилити файл" }));
        expect(await form.findByText("Напишіть, чому відхиляєте файл.")).toBeInTheDocument();

        await user.type(form.getByRole("textbox", { name: /Причина/ }), "Не та версія");
        await user.click(form.getByRole("button", { name: "Відхилити файл" }));
        await waitFor(() => expect(declined[0]?.body).toEqual({ reason: "Не та версія" }));
    });
});

describe("the people of a deal", () => {
    it("offers a guest no lead's role and adds a found person", async () => {
        mockDeal({ members: [makeDealMember({ user: guest, isGuest: true, position: "Фонд" })] });
        mockApi("get", "/api/v1/deal-rooms/{id}/member-candidates", [
            { id: "user-5", fullName: "Мельник Ірина", email: "iryna@odc.local", position: "Юрист", photoId: null },
        ]);
        const added = mockApi("post", "/api/v1/deal-rooms/{id}/members", 204);
        const { user } = renderDeal("members");

        expect(await screen.findByText("З іншої організації")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Дії" }));
        expect(await screen.findByRole("menuitem", { name: /Вилучити з угоди/ })).toBeInTheDocument();
        expect(screen.queryByRole("menuitem", { name: /Зробити ведучим/ })).not.toBeInTheDocument();
        await user.keyboard("{Escape}");

        await user.click(screen.getByRole("button", { name: "Додати учасників" }));
        const form = await dialog("Додати учасників");
        await user.type(form.getByRole("searchbox"), "Мельник{Enter}");
        await user.click(await form.findByRole("button", { name: /Мельник Ірина/ }));
        await user.click(form.getByRole("button", { name: "Додати до угоди" }));
        await waitFor(() => expect(added[0]?.body).toEqual({ userIds: ["user-5"], role: "Member" }));
    });

    it("lets a lead who may not create documents add people", async () => {
        mockDeal();
        renderDeal("members", makeUser({ permissions: [Permissions.dealsManage] }));

        expect(await screen.findByRole("button", { name: "Додати учасників" })).toBeInTheDocument();
    });

    it("lets a member leave", async () => {
        const me = makeUser({ permissions: [] });
        mockDeal({ deal: memberDeal, members: [makeDealMember({ user: makeUserRef({ id: me.id, fullName: me.fullName }) })] });
        const left = mockApi("delete", "/api/v1/deal-rooms/{id}/members/{userId}", 204);
        const { user } = renderDeal("members", me);

        await user.click(await screen.findByRole("button", { name: "Вийти з угоди" }));
        await user.click((await dialog("Вийти з угоди?")).getByRole("button", { name: "Вийти з угоди" }));
        expect(await navigatedTo()).toBe("/deals");
        expect(left[0]?.path).toContain(me.id);
    });
});

describe("the timeline of a deal", () => {
    it("tells the events and orders them as a file", async () => {
        mockDeal();
        mockApi("get", "/api/v1/deal-rooms/{id}/timeline", {
            events: makePage([
                makeEvent({
                    kind: null,
                    documentEvent: "Signed",
                    documentId: "doc-1",
                    registrationNumber: "2026/000001",
                    title: "Договір",
                }),
                makeEvent({ kind: "MemberAdded", person: guest }),
            ]),
            since: null,
            isTruncated: false,
        });
        const orders = mockApi("post", "/api/v1/deal-room-exports", makeJob({ kind: "documents.deal-timeline" }));
        const { user } = renderDeal("timeline");

        expect(await screen.findByText("Документ підписано")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "№ 2026/000001 · Договір" })).toHaveAttribute("href", "/documents/doc-1");
        expect(screen.getByText("Учасника додано до угоди")).toBeInTheDocument();
        expect(screen.getByText(guest.fullName)).toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: /Експорт/ }));
        await user.click(await screen.findByRole("menuitem", { name: /PDF/ }));
        await waitFor(() => expect(orders[0]?.body).toEqual({ roomId: dealId, format: "Pdf" }));
        expect(orders[0]?.headers.get("Idempotency-Key")).toBeTruthy();
    });

    it("exports nothing for a guest", async () => {
        mockDeal({ deal: makeDeal({ canLead: false, isGuest: true, myRole: "Member", counterparties: [] }) });
        mockApi("get", "/api/v1/deal-rooms/{id}/timeline", {
            events: makePage([makeEvent()]),
            since: "2026-12-05T09:00:00Z",
            isTruncated: false,
        });
        renderDeal("timeline", makeUser({ permissions: [] }));

        expect(await screen.findByText("Угоду створено")).toBeInTheDocument();
        expect(screen.getByText(/відколи Вас додано до угоди/)).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: /Експорт/ })).not.toBeInTheDocument();
    });

    it("says nothing of a beginning to whoever is in the deal since it was created", async () => {
        const deal = makeDeal();
        mockDeal({ deal });
        mockApi("get", "/api/v1/deal-rooms/{id}/timeline", { events: makePage([makeEvent()]), since: deal.createdAt, isTruncated: false });
        renderDeal("timeline");

        expect(await screen.findByText("Угоду створено")).toBeInTheDocument();
        expect(screen.getByText("Що й коли відбувалося в угоді. Спочатку найновіше.")).toBeInTheDocument();
        expect(screen.queryByText(/відколи Вас додано до угоди/)).not.toBeInTheDocument();
    });
});
