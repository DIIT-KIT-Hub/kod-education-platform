import { act, screen, waitFor } from "@testing-library/react";
import { useQuery } from "@tanstack/react-query";
import { afterEach, describe, expect, it, vi } from "vitest";
import { api } from "@/shared/api/client";
import { describeError, unwrap } from "@/shared/api/problem";
import { toast } from "@/shared/ui/Toast";
import { makeAuthContext, makeMaintenance, type Schemas } from "@/test/factories";
import { renderPage, type RenderOptions } from "@/test/render";
import { json, mockApi } from "@/test/server";
import { MaintenanceFrame } from "./MaintenanceFrame";
import { maintenanceKeys } from "./status";

/**
 * A page with a form, a load and a change.
 * @returns The page.
 */
function Page() {
    const news = useQuery({
        queryKey: ["news", "categories"],
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/news-categories", { signal })),
    });

    /**
     * Makes a change twice at once, as two parts of a page may.
     */
    function save(): void {
        for (let times = 0; times < 2; times++) {
            unwrap(api.POST("/api/v1/chats", { body: { title: null, memberIds: ["1"] } })).catch((failure: unknown) =>
                toast(describeError(failure, "Не вдалося."), { tone: "error" }),
            );
        }
    }

    return (
        <main data-loaded={news.isSuccess}>
            <input aria-label="Назва" />
            <button type="button" onClick={save}>
                Зберегти
            </button>
        </main>
    );
}

/**
 * Shows the page inside the frame.
 * @param options The address and the user.
 * @returns The page.
 */
function show(options: RenderOptions = {}) {
    return renderPage(
        <MaintenanceFrame>
            <Page />
        </MaintenanceFrame>,
        options,
    );
}

/**
 * A refusal of the gate.
 * @param code The code.
 * @param maintenance The state it carries.
 * @param detail The message.
 * @returns The answer.
 */
function refusal(code: string, maintenance: Schemas["MaintenanceStatusDto"], detail: string): Response {
    const { now, phase, window } = maintenance;
    return json({ title: code, code, detail, status: 503, maintenance: { now, phase, window } }, 503);
}

/** The heading of the page of the maintenance. */
const heading = { name: "Кабінет на обслуговуванні" };

afterEach(() => {
    vi.restoreAllMocks();
});

describe("a closed cabinet", () => {
    it("covers the page, keeps what was typed and gives the page and the focus back", async () => {
        // The random pauses are the shortest ones (yet no two numbers are alike: others name things by them).
        let last = 0;
        vi.spyOn(Math, "random").mockImplementation(() => (last += 1e-6));
        const loads = mockApi("get", "/api/v1/news-categories", []);
        const { user, queryClient } = show();
        const field = screen.getByLabelText("Назва");
        await user.type(field, "Наказ");
        await waitFor(() => expect(loads).toHaveLength(1));

        mockApi("get", "/api/v1/maintenance", makeMaintenance("Full", { message: "Оновлюємо сервер." }));
        await act(() => queryClient.refetchQueries({ queryKey: maintenanceKeys.status }));
        const title = await screen.findByRole("heading", heading);
        expect(title).toHaveFocus();
        expect(screen.getByRole("dialog", heading)).toHaveTextContent("Оновлюємо сервер.");
        expect(field.closest("[inert]")).not.toBeNull();
        expect(field).toHaveValue("Наказ");
        expect(document.title).toBe("Кабінет на обслуговуванні · КОД");
        expect(screen.queryByRole("link", { name: "Керувати обслуговуванням" })).not.toBeInTheDocument();

        // Once the cabinet opens, everything the page holds is loaded again, who is signed in too.
        const contexts = mockApi("get", "/api/v1/auth/context", makeAuthContext());
        mockApi("get", "/api/v1/maintenance", makeMaintenance("None"));
        await user.click(screen.getByRole("button", { name: "Перевірити зараз" }));
        await waitFor(() => expect(screen.queryByRole("heading", heading)).not.toBeInTheDocument());
        expect(field.closest("[inert]")).toBeNull();
        expect(field).toHaveValue("Наказ");
        await waitFor(() => expect(field).toHaveFocus());
        await waitFor(() => expect(loads.length).toBeGreaterThan(1));
        await waitFor(() => expect(contexts).toHaveLength(1));
    });

    it("shows itself after a refused load, without a toast or another try", async () => {
        const closed = makeMaintenance("Full");
        mockApi("get", "/api/v1/maintenance", closed);
        const loads = mockApi("get", "/api/v1/news-categories", refusal("maintenance", closed, "Кабінет закрито."));
        show();

        expect(await screen.findByRole("heading", heading)).toBeInTheDocument();
        expect(screen.queryByText("Кабінет закрито.")).not.toBeInTheDocument();
        expect(loads).toHaveLength(1);
    });

    it("leads whoever manages the maintenance to its page and does not cover that page", async () => {
        mockApi("get", "/api/v1/news-categories", []);
        mockApi("get", "/api/v1/maintenance", makeMaintenance("Full", {}, { canManage: true }));
        const { unmount } = show();
        expect(await screen.findByRole("link", { name: "Керувати обслуговуванням" })).toHaveAttribute("href", "/admin/maintenance");
        unmount();

        const { queryClient } = show({ path: "/admin/maintenance" });
        await waitFor(() => expect(queryClient.isFetching()).toBe(0));
        expect(screen.queryByRole("heading", heading)).not.toBeInTheDocument();
    });

    it.each([
        { name: "the sign-in", options: { path: "/account/login", user: null } },
        { name: "the check of a paper copy", options: { path: "/verify" } },
    ])("does not cover $name", async ({ options }) => {
        mockApi("get", "/api/v1/news-categories", []);
        mockApi("get", "/api/v1/maintenance", makeMaintenance("Full"));
        const { queryClient } = show(options);

        await waitFor(() => expect(queryClient.getQueryData(maintenanceKeys.status)).toMatchObject({ phase: "Full" }));
        expect(screen.queryByRole("heading", heading)).not.toBeInTheDocument();
    });
});

describe("the bypass", () => {
    it("shows a strip instead of the cover, which turns it off", async () => {
        mockApi("get", "/api/v1/news-categories", []);
        mockApi("get", "/api/v1/maintenance", makeMaintenance("Full", {}, { canManage: true, bypass: true }));
        const ended = mockApi("delete", "/api/v1/maintenance/bypass", 204);
        const { user } = show();

        expect(await screen.findByRole("region", { name: "Обхід обслуговування" })).toHaveTextContent(
            "Ви працюєте в обхід обслуговування. Інші користувачі зараз не мають доступу.",
        );
        expect(screen.queryByRole("heading", heading)).not.toBeInTheDocument();

        mockApi("get", "/api/v1/maintenance", makeMaintenance("Full", {}, { canManage: true }));
        await user.click(screen.getByRole("button", { name: "Вимкнути обхід" }));
        expect(await screen.findByRole("heading", heading)).toBeInTheDocument();
        expect(ended).toHaveLength(1);
    });
});

describe("a change refused while the cabinet is read-only", () => {
    it("is told once in the server's words, and the page learns of the maintenance from it", async () => {
        mockApi("get", "/api/v1/news-categories", []);
        const { user, queryClient } = show();
        await waitFor(() => expect(queryClient.isFetching()).toBe(0));
        // The server's clock goes on: an answer older than what is known would be left out.
        const later = makeMaintenance("ReadOnly", {}, { now: new Date(Date.now() + 1000).toISOString() });
        const saves = mockApi("post", "/api/v1/chats", refusal("maintenance_read_only", later, "Не збережено."));

        await user.click(screen.getByRole("button", { name: "Зберегти" }));

        expect(await screen.findAllByText("Не збережено.")).toHaveLength(1);
        expect(saves).toHaveLength(2);
        expect(queryClient.getQueryData(maintenanceKeys.status)).toMatchObject({ phase: "ReadOnly" });
    });
});
