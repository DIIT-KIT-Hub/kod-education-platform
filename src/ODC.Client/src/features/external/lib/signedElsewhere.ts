import type { ExternalChallengeDto, SigningSessionDto } from "@/shared/api/schema";
import { saveBlob } from "@/shared/lib/download";
import { asLevel, effectivePackaging } from "@/shared/signing/formats";
import { fromBase64, toBase64 } from "@/shared/signing/taxNumberConfirmation";
import { externalFileUrl, externalSignedFileUrl, externalSigningApi } from "@/features/external/api/externalSigningApi";

/** The largest signed statement: its base64 must fit into the 2 MB the server takes. */
export const maxStatementBytes = 1.5 * 1024 * 1024;

/** The largest signed document (matches DocumentFileRules.MaxSignatureSize of the server). */
export const maxSignedDocumentBytes = 40 * 1024 * 1024;

/**
 * Hands the statement to the browser to save, so that the person signs it in a program of their own.
 * @param statement The statement of the server.
 */
export function saveStatement(statement: ExternalChallengeDto): void {
    const name = statement.fileName ?? (statement.format === "PAdES" ? "statement.pdf" : "statement.txt");
    saveBlob(new Blob([fromBase64(statement.data)], { type: statement.contentType ?? "application/octet-stream" }), name);
}

/**
 * Sends the statement signed outside the cabinet, whole.
 * @param statement The statement that was signed.
 * @param file The signed file.
 */
export async function sendStatement(statement: ExternalChallengeDto, file: File): Promise<void> {
    const signed = toBase64(new Uint8Array(await file.arrayBuffer()));
    await externalSigningApi.identify(statement.challenge, signed);
}

/**
 * Where the file to sign is: the newest signed version, to which the signature is added, else the document itself.
 * @param session The signing session.
 * @returns The address.
 */
export function fileToSign(session: SigningSessionDto): string {
    return session.baseSignatureId ? externalSignedFileUrl : externalFileUrl;
}

/**
 * Tells whether another person signed since the file to sign was given out: a signature made on that file would be lost.
 * @param before The session the file belongs to.
 * @param now The session the server answers now.
 * @returns Whether the file has to be downloaded again.
 */
export function isOutdated(before: SigningSessionDto, now: SigningSessionDto): boolean {
    return before.baseSignatureId !== now.baseSignatureId;
}

/**
 * Sends the document signed outside the cabinet. The turn is renewed first, since the person may have signed for longer than
 * it lasts.
 * @param session The session the signed file belongs to.
 * @param file The signed file.
 * @returns Null once the signature is stored, or the new session when another person signed meanwhile and nothing was sent.
 */
export async function sendSignedDocument(session: SigningSessionDto, file: File): Promise<SigningSessionDto | null> {
    const now = await externalSigningApi.takeTurn();
    if (isOutdated(session, now)) {
        return now;
    }

    const { format, packaging, level, international } = now.profile;
    await externalSigningApi.sign({
        format,
        packaging: effectivePackaging(format, packaging),
        level: asLevel(format, level, international),
        keyMedia: "External",
        signature: file,
        baseSignatureId: now.baseSignatureId,
    });
    return null;
}
