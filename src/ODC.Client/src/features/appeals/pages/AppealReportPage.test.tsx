import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { captureDownloads } from "@/test/downloads";
import type { Schemas } from "@/test/factories";
import { exportAs } from "@/test/jobs";
import { renderPage } from "@/test/render";
import { file, mockApi } from "@/test/server";
import { AppealReportPage } from "./AppealReportPage";

/** The figures of a row. */
const total: Schemas["AppealReportRowDto"] = {
    name: "Усього",
    received: 12,
    inTime: 7,
    late: 1,
    pending: 2,
    overdue: 1,
    notConsidered: 1,
};

/** A report with one breakdown. */
const report: Schemas["AppealReportDto"] = {
    from: "2026-01-01",
    to: "2026-06-30",
    total,
    collective: 3,
    repeated: 4,
    sections: [{ dimension: "Kind", name: "Вид звернення", rows: [{ ...total, name: "Скарга" }] }],
};

describe("AppealReportPage", () => {
    it("shows the figures and the breakdowns, and exports them", async () => {
        const saved = captureDownloads();
        const calls = mockApi("get", "/api/v1/appeals/report", report);
        const exported = mockApi("post", "/api/v1/appeals/report-exports", () => file("appeals-2026.xlsx"));
        const { user } = renderPage(<AppealReportPage />, {
            path: "/appeals/report",
            url: "/appeals/report?from=2026-01-01&to=2026-06-30",
        });

        const figures = within(await screen.findByRole("region", { name: "Показники" }));
        expect(figures.getByText("12")).toBeInTheDocument();
        expect(within(screen.getByRole("table", { name: "Вид звернення" })).getByText("Скарга")).toBeInTheDocument();
        expect(calls[0]?.query.get("from")).toBe("2026-01-01");

        await exportAs(user, "Excel");
        await waitFor(() => expect(saved.map((item) => item.name)).toEqual(["appeals-2026.xlsx"]));
        expect(exported[0]?.body).toEqual({ format: "Xlsx", from: "2026-01-01", to: "2026-06-30" });
    });

    it("pages and sorts every breakdown on its own", async () => {
        const topics = Array.from({ length: 12 }, (_, index) => ({ ...total, name: `Тема ${index + 1}`, late: index }));
        const answer: Schemas["AppealReportDto"] = {
            ...report,
            sections: [...report.sections, { dimension: "Topic", name: "Тема", rows: topics }],
        };
        mockApi("get", "/api/v1/appeals/report", answer);
        const { user } = renderPage(<AppealReportPage />, {
            path: "/appeals/report",
            url: "/appeals/report?from=2026-01-01&to=2026-06-30",
        });
        const table = within(await screen.findByRole("table", { name: "Тема" }));
        expect(table.getAllByRole("row")).toHaveLength(11);
        expect(table.queryByText("Тема 12")).not.toBeInTheDocument();

        await user.click(table.getByRole("button", { name: "Із запізненням" }));
        const heading = table.getByRole("button", { name: "Із запізненням" }).closest("th");
        await waitFor(() => expect(heading).toHaveAttribute("aria-sort", "ascending"));
        await user.click(table.getByRole("button", { name: "Із запізненням" }));

        await waitFor(() => expect(heading).toHaveAttribute("aria-sort", "descending"));
        expect(table.getAllByRole("row")[1]).toHaveTextContent("Тема 12");
        const kinds = within(screen.getByRole("table", { name: "Вид звернення" }));
        expect(kinds.getByRole("button", { name: "Із запізненням" }).closest("th")).not.toHaveAttribute("aria-sort");
        // The rows of a breakdown lead nowhere.
        expect(table.queryByRole("link")).not.toBeInTheDocument();
    });

    it("asks for nothing while the period is wrong", async () => {
        const calls = mockApi("get", "/api/v1/appeals/report", report);
        renderPage(<AppealReportPage />, { path: "/appeals/report", url: "/appeals/report?from=2026-06-30&to=2026-01-01" });

        expect(await screen.findByText(/^Оберіть період до п'яти років/)).toBeInTheDocument();
        const period = within(screen.getByRole("group", { name: "Період звіту" }));
        expect(period.getByRole("textbox", { name: "Перший день" })).toHaveAccessibleDescription(/^Оберіть період до п'яти років/);
        expect(period.getByRole("textbox", { name: "Останній день" })).toBeInvalid();
        expect(screen.queryByRole("button", { name: "Експорт" })).not.toBeInTheDocument();
        expect(calls).toHaveLength(0);
    });

    it("counts another period and forgets the pages of the former one", async () => {
        const calls = mockApi("get", "/api/v1/appeals/report", report);
        renderPage(<AppealReportPage />, { path: "/appeals/report", url: "/appeals/report?from=2026-01-01&to=2026-06-30" });
        await screen.findByRole("region", { name: "Показники" });

        for (const [label, day] of [
            ["Перший день", "01.02.2026"],
            ["Останній день", "31.05.2026"],
        ] as const) {
            const field = screen.getByRole("textbox", { name: label });
            fireEvent.change(field, { target: { value: day } });
            fireEvent.blur(field);
        }

        await waitFor(() => expect(calls.at(-1)?.query.get("to")).toBe("2026-05-31"));
        expect(calls.at(-1)?.query.get("from")).toBe("2026-02-01");
    });
});
