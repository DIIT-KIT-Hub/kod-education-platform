import { act, screen, waitFor } from "@testing-library/react";
import { expect, it } from "vitest";
import { clearToastsAfterEach, makeCatalog, makeRoleDetails } from "@/features/admin/testing/helpers";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { RoleEditorPage } from "./RoleEditorPage";

clearToastsAfterEach();

it("does not give back a permission somebody else has withdrawn (review R11-E01)", async () => {
    const old = makeRoleDetails({ permissions: ["documents.view", "users.manage"], revision: "1" });
    let answer = old;
    mockApi("get", "/api/v1/permissions", makeCatalog());
    const reads = mockApi("get", "/api/v1/roles/{id}", () => Response.json(answer));
    const saved = mockApi("put", "/api/v1/roles/{id}", 204);
    const page = renderPage(<RoleEditorPage />, { path: "/admin/roles/:id", url: `/admin/roles/${old.id}` });
    await screen.findByRole("textbox", { name: /Назва/ });
    await act(() => page.router.navigate("/admin/roles"));
    answer = makeRoleDetails({ permissions: ["documents.view"], revision: "2" });
    await act(() => page.router.navigate(`/admin/roles/${old.id}`));
    await waitFor(() => expect(reads).toHaveLength(2));
    await waitFor(() => expect(page.queryClient.isFetching()).toBe(0));
    await page.user.type(await screen.findByRole("textbox", { name: /Опис/ }), "!");
    await page.user.click(screen.getByRole("button", { name: "Зберегти" }));
    await waitFor(() => expect(saved).toHaveLength(1));
    expect(saved[0]?.body).toMatchObject({ permissions: ["documents.view"], revision: "2" });
});
