import { apiUrl } from "@/shared/api/organization";

/**
 * Opens a finished PDF of the server in a new tab, whose own viewer prints it: the file has the pages and the margins the
 * server gave it, so no address of the site and no stray sheet gets on the paper. A frame on the page could not show it:
 * the content security policy of the cabinet allows no frames.
 * @param path The path of the file under the API (`/api/v1/documents/{id}/sheet.pdf`), with its filters if it has any.
 */
export function openPrintable(path: string): void {
    window.open(apiUrl(`${path}${path.includes("?") ? "&" : "?"}inline=true`), "_blank", "noopener,noreferrer");
}
