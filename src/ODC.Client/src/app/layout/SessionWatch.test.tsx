import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { SessionWatch } from "./SessionWatch";

describe("SessionWatch", () => {
    it("asks an idle person whether they are here and prolongs the sign-in", async () => {
        mockApi("get", "/api/v1/auth/session", { secondsLeft: 100, canExtend: true });
        const reports = mockApi("put", "/api/v1/auth/session/activity", { secondsLeft: 3600, canExtend: true });
        renderPage(<SessionWatch />);

        expect(await screen.findByRole("dialog", { name: "Ви ще тут?" })).toBeInTheDocument();
        await userEvent.click(screen.getByRole("button", { name: "Продовжити роботу" }));

        await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
        expect(reports.length).toBeGreaterThan(0);
    });

    it("tells of the end nothing moves without a button under the next key, and once", async () => {
        mockApi("get", "/api/v1/auth/session", { secondsLeft: 200, canExtend: false });
        const reports = mockApi("put", "/api/v1/auth/session/activity", { secondsLeft: 200, canExtend: false });
        renderPage(<SessionWatch />);

        expect(await screen.findByRole("dialog", { name: "Сеанс скоро завершиться" })).toBeInTheDocument();
        expect(screen.getByText(/Збережіть роботу/)).toHaveFocus();
        await userEvent.click(screen.getByRole("button", { name: "Зрозуміло" }));

        expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
        expect(reports).toEqual([]);
    });

    it("shows nothing while there is time", async () => {
        const asked = mockApi("get", "/api/v1/auth/session", { secondsLeft: 3600, canExtend: true });
        renderPage(<SessionWatch />);

        await waitFor(() => expect(asked).toHaveLength(1));
        expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    });
});
