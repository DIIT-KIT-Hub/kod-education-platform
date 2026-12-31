import { screen, waitFor } from "@testing-library/react";
import { expect, it, vi } from "vitest";
import { makeJob } from "@/test/jobs";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { ExchangePage } from "./ExchangePage";

vi.mock("@/shared/realtime/live", () => import("@/shared/realtime/fakeLive"));

it("the mark new after coming back (R11-F05)", async () => {
    let isNew = true;
    mockApi("get", "/api/v1/jobs", () =>
        Response.json({ items: [makeJob({ isNew })], page: 1, pageSize: 10, totalCount: 1, totalPages: 1 }),
    );
    mockApi("get", "/api/v1/jobs/unseen", { exports: 0, imports: 0 });
    mockApi("post", "/api/v1/jobs/seen", () => {
        isNew = false;
        return new Response(null, { status: 204 });
    });
    const page = renderPage(<ExchangePage />, { path: "/exchange", url: "/exchange" });
    expect(await screen.findByText("Новий")).toBeInTheDocument();
    await waitFor(() => expect(isNew).toBe(false));
    await page.router.navigate("/other");
    await waitFor(() => expect(screen.queryByText("Новий")).not.toBeInTheDocument());
    await page.router.navigate("/exchange");
    await screen.findByRole("table");
    await waitFor(() => expect(page.queryClient.isFetching()).toBe(0));
    expect(screen.queryByText("Новий")).not.toBeInTheDocument();
});
