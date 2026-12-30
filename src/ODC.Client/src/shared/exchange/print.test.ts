import { expect, it, onTestFinished, vi } from "vitest";
import { openPrintable } from "./print";

it("opens the server's PDF in a new tab that knows nothing of this page", () => {
    const open = vi.spyOn(window, "open").mockReturnValue(null);
    onTestFinished(() => open.mockRestore());

    openPrintable("/api/v1/documents/doc-1/sheet.pdf");

    expect(open).toHaveBeenCalledExactlyOnceWith("/api/v1/documents/doc-1/sheet.pdf?inline=true", "_blank", "noopener,noreferrer");
});
