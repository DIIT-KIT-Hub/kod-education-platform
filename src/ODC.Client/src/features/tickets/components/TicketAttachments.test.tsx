import { screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { TicketAttachments } from "./TicketAttachments";

/**
 * An attachment of a message.
 * @param id The identifier.
 * @param fileName The name.
 * @param contentType The media type.
 * @param isImage Whether it is a photo.
 * @returns The attachment.
 */
function attachment(id: string, fileName: string, contentType: string, isImage = false): Schemas["TicketAttachmentDto"] {
    const url = `/api/v1/tickets/t1/attachments/${id}`;
    return {
        id,
        isImage,
        fileName,
        contentType,
        size: 2048,
        width: isImage ? 800 : null,
        height: isImage ? 600 : null,
        url,
        thumbnailUrl: isImage ? `${url}?thumb` : null,
    };
}

/**
 * The icon drawn in a file card.
 * @param name The file name.
 * @returns The Lucide class of the icon.
 */
function iconOf(name: string): string {
    const link = screen.getByRole("link", { name: new RegExp(name) });
    return [...(link.querySelector("svg")?.classList ?? [])].find((value) => value.startsWith("lucide-")) ?? "";
}

describe("TicketAttachments", () => {
    it("lists files to download with their size and an icon of their kind", () => {
        renderPage(
            <TicketAttachments
                items={[
                    attachment("a1", "zvit.pdf", "application/pdf"),
                    attachment("a2", "archive.zip", "application/zip"),
                    attachment("a5", "scan.tiff", "image/tiff"),
                ]}
            />,
        );

        const pdf = screen.getByRole("link", { name: /zvit.pdf/ });
        expect(pdf).toHaveAttribute("href", "/api/v1/tickets/t1/attachments/a1");
        expect(pdf).toHaveAttribute("download", "zvit.pdf");
        expect(pdf).toHaveTextContent("2 КБ");
        expect(iconOf("zvit")).toBe("lucide-file-text");
        expect(iconOf("archive")).toBe("lucide-file-archive");
        expect(iconOf("scan")).toBe("lucide-file-image");
        expect(screen.queryByRole("button")).not.toBeInTheDocument();
    });

    it("shows photos as tiles that open in full size with a download", async () => {
        const page = renderPage(
            <TicketAttachments items={[attachment("p1", "photo.jpg", "image/avif", true), attachment("f1", "a.txt", "text/plain")]} />,
        );

        const tile = screen.getByRole("button", { name: "Відкрити фото photo.jpg" });
        expect(within(tile).getByRole("img", { name: "photo.jpg" })).toHaveAttribute("src", "/api/v1/tickets/t1/attachments/p1?thumb");
        await page.user.click(tile);

        const viewer = screen.getByRole("dialog", { name: "photo.jpg" });
        expect(within(viewer).getByRole("img", { name: "photo.jpg" })).toHaveAttribute("src", "/api/v1/tickets/t1/attachments/p1");
        expect(within(viewer).getByRole("link", { name: "Завантажити" })).toHaveAttribute("download", "photo.jpg");
        await page.user.click(within(viewer).getAllByRole("button", { name: "Закрити" }).at(-1) as HTMLElement);
        expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    });
});
