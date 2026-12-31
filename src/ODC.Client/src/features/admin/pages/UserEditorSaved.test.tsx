import { act, screen, waitFor } from "@testing-library/react";
import { expect, it } from "vitest";
import { Permissions } from "@/shared/session/session";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import {
    clearToastsAfterEach,
    makeCatalog,
    makeRoleOptions,
    makeUnitOptions,
    makeUserDetails,
    userWith,
} from "@/features/admin/testing/helpers";
import { UserEditorPage } from "./UserEditorPage";

clearToastsAfterEach();

function open(delay = 0) {
    let current = makeUserDetails({ taxNumber: "", revision: "1" });
    const reads = mockApi("get", "/api/v1/users/{id}", async () => {
        const answer = current;
        if (reads.length > 1 && delay) await new Promise((r) => setTimeout(r, delay));
        return Response.json(answer);
    });
    mockApi("get", "/api/v1/members/{memberId}/absences", { absences: [], standsInFor: [], canRecord: true });
    mockApi("get", "/api/v1/users/units", makeUnitOptions());
    mockApi("get", "/api/v1/users/roles", makeRoleOptions());
    mockApi("get", "/api/v1/permissions", makeCatalog());
    mockApi("get", "/api/v1/users/{id}/sign-in-links", []);
    const saved = mockApi("put", "/api/v1/users/{id}", (request) => {
        const body = request.body as { revision: string; middleName: string; phoneNumber: string };
        if (body.revision !== current.revision) return problem(409, "concurrency", "Дані змінилися.");
        current = {
            ...current,
            middleName: body.middleName,
            phoneNumber: body.phoneNumber,
            revision: String(Number(current.revision) + 1),
        };
        return new Response(null, { status: 204 });
    });
    const page = renderPage(<UserEditorPage />, {
        path: "/admin/users/:id",
        url: `/admin/users/${current.id}`,
        user: userWith(...Object.values(Permissions)),
    });
    return { page, saved, reads };
}

it("keeps the focus on the button after a save (R11-F03)", async () => {
    const { page } = open();
    await page.user.type(await screen.findByRole("textbox", { name: /По батькові/ }), "x");
    const save = screen.getByRole("button", { name: /^Зберегти/ });
    await page.user.click(save);
    await screen.findByText("Зміни збережено");
    await waitFor(() => expect(page.queryClient.isFetching()).toBe(0));
    expect(document.activeElement).not.toBe(document.body);
});

it("typing while the saved account is read again is no foreign change (R11-F03)", async () => {
    const { page, saved } = open(600);
    await page.user.type(await screen.findByRole("textbox", { name: /По батькові/ }), "x");
    await page.user.click(screen.getByRole("button", { name: /^Зберегти/ }));
    await waitFor(() => expect(saved).toHaveLength(1));
    await act(() => new Promise((r) => setTimeout(r, 50)));
    await page.user.type(screen.getByRole("textbox", { name: /Телефон|телефон/ }), "9");
    await screen.findByText("Зміни збережено");
    await waitFor(() => expect(page.queryClient.isFetching()).toBe(0));
    await page.user.click(screen.getByRole("button", { name: /^Зберегти/ }));
    await waitFor(() => expect(saved).toHaveLength(2));
    await act(() => new Promise((r) => setTimeout(r, 200)));
    expect(screen.queryByText("Обліковий запис змінено в іншому місці")).not.toBeInTheDocument();
});
