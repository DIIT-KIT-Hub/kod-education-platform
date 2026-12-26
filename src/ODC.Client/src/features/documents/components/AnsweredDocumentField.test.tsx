import { screen, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { makePage } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { makeAwaitingRow } from "@/features/documents/testing/helpers";
import { AnsweredDocumentField } from "./AnsweredDocumentField";

describe("AnsweredDocumentField", () => {
    it("asks the server to leave out the document itself and gives the chosen one", async () => {
        const incoming = makeAwaitingRow("doc-2", { title: "Запит постачальника" });
        const searched = mockApi("get", "/api/v1/documents", makePage([incoming]));
        const onChange = vi.fn();
        const { user } = renderPage(<AnsweredDocumentField documentId="doc-1" document={null} onChange={onChange} />);

        await user.type(screen.getByRole("searchbox"), "запит{Enter}");
        await user.click(await screen.findByRole("button", { name: /Запит постачальника/ }));

        await waitFor(() => expect(onChange).toHaveBeenCalledWith(incoming));
        expect(searched.at(-1)?.query.getAll("Exclude")).toEqual(["doc-1"]);
    });
});
