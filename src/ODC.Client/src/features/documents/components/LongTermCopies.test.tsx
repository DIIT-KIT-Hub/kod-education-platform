import { screen, waitFor } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { makeLongTermCopy } from "@/features/documents/testing/longTermCopies";
import { LongTermCopies } from "./LongTermCopies";

/**
 * Renders the card.
 * @param answer What the server tells of the copies.
 * @returns The reads of the copies.
 */
function renderCopies(answer: Schemas["DocumentLongTermCopiesDto"]) {
    const calls = mockApi("get", "/api/v1/documents/{id}/long-term-copies", answer);
    renderPage(<LongTermCopies document={{ id: "doc-1", signatures: [] }} />);
    return calls;
}

describe("LongTermCopies", () => {
    it("shows the original and the copy, each with its download", async () => {
        renderCopies({ absence: null, copies: [makeLongTermCopy()] });

        expect(await screen.findByText("Оригінал з підписами — не змінювався")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Завантажити оригінал" })).toHaveAttribute(
            "href",
            "/api/v1/documents/doc-1/signatures/sig-1/file",
        );
        expect(screen.getByRole("link", { name: "Завантажити копію" })).toHaveAttribute(
            "href",
            "/api/v1/documents/doc-1/signatures/sig-1/long-term-copy",
        );
        expect(screen.getByText(/^Архівних позначок часу: 2\. Остання — .+, служба КНЕДП Служба часу$/u)).toBeInTheDocument();
        expect(screen.getByText(/^Наступне продовження — до 20 червня 2028/u)).toBeInTheDocument();
        expect(screen.getByText(`SHA-256: ${"b".repeat(64)}`)).toBeInTheDocument();
    });

    it("keeps the copy whose last time-stamp ended, without a next day", async () => {
        renderCopies({ absence: null, copies: [makeLongTermCopy({ failure: "Lapsed", failedAt: "2028-12-21T10:00:00Z" })] });

        expect(await screen.findByText(/продовжити копію вже не можна/u)).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Завантажити копію" })).toBeInTheDocument();
        expect(screen.queryByText(/Наступне продовження/u)).not.toBeInTheDocument();
    });

    it("offers no damaged copy", async () => {
        renderCopies({ absence: null, copies: [makeLongTermCopy({ isDamaged: true, isAvailable: false })] });

        expect(await screen.findByText("Копію пошкоджено")).toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "Завантажити копію" })).not.toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Завантажити оригінал" })).toBeInTheDocument();
    });

    it("says of a first attempt that failed that there is no copy yet", async () => {
        const copy = makeLongTermCopy({
            sha256: null,
            size: null,
            stampCount: 0,
            lastStampedAt: null,
            authority: null,
            renewAt: null,
            isAvailable: false,
            failure: "OriginalDamaged",
        });
        renderCopies({ absence: null, copies: [copy] });

        expect(await screen.findByText("Копію не створено")).toBeInTheDocument();
        expect(screen.queryByText(/не змінювався/u)).not.toBeInTheDocument();
        expect(screen.queryByText("Довгострокова копія")).not.toBeInTheDocument();
    });

    it("tells why there is no copy", async () => {
        renderCopies({ absence: "CaseNotClosed", copies: [] });

        expect(await screen.findByText(/а справу закриють/u)).toBeInTheDocument();
    });

    it.each([null, "Off"] as const)("shows nothing for the absence %s", async (absence) => {
        const calls = renderCopies({ absence, copies: [] });

        await waitFor(() => expect(calls).toHaveLength(1));
        expect(screen.queryByText("Довгострокове зберігання")).not.toBeInTheDocument();
    });
});
