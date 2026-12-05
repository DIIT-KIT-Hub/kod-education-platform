import { screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { Attachments } from "./Attachments";

/**
 * An attachment of a message.
 * @param id The identifier.
 * @param fileName The name.
 * @param contentType The media type.
 * @param kind A photo or a file.
 * @returns The attachment.
 */
function attachment(
    id: string,
    fileName: string,
    contentType: string,
    kind: Schemas["ChatAttachmentKind"] = "File",
): Schemas["ChatAttachmentDto"] {
    const url = `/api/v1/chats/c1/attachments/${id}`;
    return {
        id,
        kind,
        fileName,
        contentType,
        size: 2048,
        width: kind === "Image" ? 800 : null,
        height: kind === "Image" ? 600 : null,
        url,
        thumbnailUrl: kind === "Image" ? `${url}?thumb` : null,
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

describe("Attachments", () => {
    it("lists files to download with their size and an icon of their kind", () => {
        renderPage(
            <Attachments
                items={[
                    attachment("a1", "zvit.pdf", "application/pdf"),
                    attachment("a2", "archive.zip", "application/zip"),
                    attachment("a3", "voice.ogg", "audio/ogg"),
                    attachment("a4", "clip.mp4", "video/mp4"),
                    attachment("a5", "scan.tiff", "image/tiff"),
                ]}
            />,
        );

        const pdf = screen.getByRole("link", { name: /zvit.pdf/ });
        expect(pdf).toHaveAttribute("href", "/api/v1/chats/c1/attachments/a1");
        expect(pdf).toHaveAttribute("download", "zvit.pdf");
        expect(pdf).toHaveTextContent("2 КБ");
        expect(iconOf("zvit")).toBe("lucide-file-text");
        expect(iconOf("archive")).toBe("lucide-file-archive");
        expect(iconOf("voice")).toBe("lucide-file-headphone");
        expect(iconOf("clip")).toBe("lucide-file-play");
        expect(iconOf("scan")).toBe("lucide-file-image");
        expect(screen.queryByRole("button")).not.toBeInTheDocument();
    });

    it("shows photos as tiles that open in full size with a download", async () => {
        const page = renderPage(
            <Attachments items={[attachment("p1", "photo.jpg", "image/avif", "Image"), attachment("f1", "a.txt", "text/plain")]} />,
        );

        const tile = screen.getByRole("button", { name: "Відкрити фото photo.jpg" });
        expect(within(tile).getByRole("img", { name: "photo.jpg" })).toHaveAttribute("src", "/api/v1/chats/c1/attachments/p1?thumb");
        await page.user.click(tile);

        const viewer = screen.getByRole("dialog", { name: "photo.jpg" });
        expect(within(viewer).getByRole("img", { name: "photo.jpg" })).toHaveAttribute("src", "/api/v1/chats/c1/attachments/p1");
        expect(within(viewer).getByRole("link", { name: "Завантажити" })).toHaveAttribute("download", "photo.jpg");
        await page.user.click(within(viewer).getAllByRole("button", { name: "Закрити" }).at(-1) as HTMLElement);
        expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    });
});
