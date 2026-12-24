import { screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { renderPage } from "@/test/render";
import { DeadlineBadge } from "./DeadlineBadge";

beforeEach(() => {
    vi.useFakeTimers({ toFake: ["Date"], now: new Date("2027-01-10T08:00:00Z") });
});

afterEach(() => {
    vi.useRealTimers();
});

describe("DeadlineBadge", () => {
    it.each([
        ["2027-01-15T21:59:59Z", "Залишилося 5 днів"],
        ["2027-01-12T21:59:59Z", "Залишилося 2 дні"],
        ["2027-01-11T21:59:59Z", "Залишився 1 день"],
        ["2027-01-10T21:59:59Z", "Сьогодні останній день"],
        ["2027-01-09T21:59:59Z", "Прострочено на 1 день"],
        ["2027-01-07T21:59:59Z", "Прострочено на 3 дні"],
    ])("says of %s: %s", (dueAt, text) => {
        renderPage(<DeadlineBadge dueAt={dueAt} />);

        expect(screen.getByText(text)).toBeInTheDocument();
    });

    it("tells the day itself in a hint", () => {
        renderPage(<DeadlineBadge dueAt="2027-01-12T21:59:59Z" />);

        expect(screen.getByTitle("Строк: до 12.01.2027")).toBeInTheDocument();
    });
});
