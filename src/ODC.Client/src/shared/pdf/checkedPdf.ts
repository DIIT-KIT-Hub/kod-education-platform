import { readFileBytes } from "@/shared/lib/download";
import { sha256 } from "@/shared/signing/formats";
import { PdfError } from "./pdfDocument";

/**
 * Reads a file of the API to show it, and checks it against the SHA-256 the server registered: the signing window signs
 * nothing else, so a person reads exactly what they will sign.
 * @param url The API address of the file.
 * @param registered The registered SHA-256, in hexadecimal.
 * @param signal Stops the download.
 * @returns The bytes. Fails with a {@link PdfError} (`changed`) when they are others.
 */
export async function readCheckedPdf(url: string, registered: string, signal: AbortSignal): Promise<ArrayBuffer> {
    const bytes = await readFileBytes(url, signal);
    if ((await sha256(bytes)) !== registered.toLowerCase()) {
        throw new PdfError("changed");
    }

    return bytes;
}
