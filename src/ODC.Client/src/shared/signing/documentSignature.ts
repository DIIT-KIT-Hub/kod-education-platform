import { i18n } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { api } from "@/shared/api/client";
import { toFormData } from "@/shared/api/formData";
import { apiUrl } from "@/shared/api/organization";
import { unwrap } from "@/shared/api/problem";
import type { SignatureProfileDto, SigningSessionDto } from "@/shared/api/schema";
import { readFileBytes } from "@/shared/lib/download";
import {
    SigningCancelledError,
    type SignAlgorithm,
    type SignFormat,
    type SigningClient,
    type SignLevel,
    type SignPackaging,
} from "./client";
import { asLevel, effectivePackaging, maxDataBytes, sha256, signatureFileName } from "./formats";
import { isCumulative } from "./previousVersion";

/**
 * A document to sign with a key already read, as the person reviewed it.
 */
export interface DocumentToSign {
    /** The document. */
    readonly id: string;
    /** The name of its file. */
    readonly fileName: string;
    /** The registered SHA-256 of its file. */
    readonly sha256: string;
    /** The signature its route asks for. */
    readonly signature: SignatureProfileDto;
    /** Whether the route asks for the seal of the organization instead of the person's signature. */
    readonly seal?: boolean;
}

/**
 * Thrown when a document must not be signed or could not be read: the message is for the person, already translated.
 */
export class DocumentNotSigned extends Error {
    /**
     * Creates the error.
     * @param message The message.
     */
    constructor(message: string) {
        super(message);
        this.name = "DocumentNotSigned";
    }
}

/**
 * The signing turn a window holds: one document at a time. The window gives it up when it is left, wherever the signing
 * of the document stopped.
 */
export class SigningTurn {
    private documentId: string | null = null;

    /**
     * Remembers that the server gave the turn.
     * @param documentId The document.
     */
    take(documentId: string): void {
        this.documentId = documentId;
    }

    /**
     * Forgets the turn: the stored signature ended it on the server.
     */
    end(): void {
        this.documentId = null;
    }

    /**
     * Tells the server that the turn is free, unless none is held. The request outlives the page.
     */
    giveUp(): void {
        const id = this.documentId;
        if (id === null) {
            return;
        }

        this.documentId = null;
        void api.DELETE("/api/v1/documents/{id}/signing-session", { params: { path: { id } }, keepalive: true }).catch(() => undefined);
    }
}

/**
 * What the server is sent with a signature.
 */
export interface SignatureUpload {
    /** The format the route asks for. */
    readonly format: SignFormat;
    /** The packaging. */
    readonly packaging: SignPackaging;
    /** The level. */
    readonly level: SignLevel;
    /** Where the key was: a file read in the browser, or a program of the signer's own that signed outside the cabinet. */
    readonly keyMedia: "File" | "External";
    /** The signature. */
    readonly signature: File;
    /** The signed version it was added to, or null for a signature of the document alone. */
    readonly baseSignatureId: string | null;
}

/**
 * How a document is reached while it is signed: a person of the cabinet and one without an account have different
 * addresses, but the steps and the checks are the same ({@link signAtDesk}).
 */
export interface SigningDesk {
    /** The address of the document's file. */
    readonly fileUrl: string;
    /**
     * The address of the signed version the signature is added to.
     * @param signatureId The newest signature.
     * @returns The address.
     */
    readonly versionUrl: (signatureId: string) => string;
    /**
     * Takes the turn to sign, or renews it.
     * @returns The signing session.
     */
    readonly takeTurn: () => Promise<SigningSessionDto>;
    /**
     * Stores the signature, which ends the turn.
     * @param body The signature with its parameters.
     * @returns Settles once it is stored.
     */
    readonly upload: (body: SignatureUpload) => Promise<unknown>;
    /** Lets the turn go when nothing was stored. It must bear that no turn was taken. */
    readonly giveUp: () => void;
}

/**
 * Signs one document with the key the worker holds, by the steps and the checks of the window that signs a single one
 * (`SigningWizard`): takes the turn, checks the SHA-256 of the file and of the version the signature is added to, signs
 * and uploads. The turn never outlives the call. The key stays in the worker: whoever read it releases it.
 * @param client The worker client.
 * @param target The document.
 * @param algorithm The algorithm of a DSTU 4145 key.
 * @param turn Where the turn is kept while it is held.
 * @param left Whether the window was left: nothing more is signed or sent then.
 */
export async function signDocument(
    client: SigningClient,
    target: DocumentToSign,
    algorithm: SignAlgorithm,
    turn: SigningTurn,
    left: () => boolean,
): Promise<void> {
    const params = { path: { id: target.id } };
    await signAtDesk(client, target, algorithm, left, {
        fileUrl: apiUrl(`/api/v1/documents/${target.id}/file`),
        versionUrl: (signatureId) => apiUrl(`/api/v1/documents/${target.id}/signatures/${signatureId}/file`),
        takeTurn: async () => {
            const session = await unwrap(api.POST("/api/v1/documents/{id}/signing-session", { params }));
            turn.take(target.id);
            return session;
        },
        upload: async (body) => {
            await unwrap(api.POST("/api/v1/documents/{id}/signatures", { params, body, bodySerializer: toFormData }));
            turn.end();
        },
        giveUp: () => turn.giveUp(),
    });
}

/**
 * The steps of {@link signDocument} at any desk.
 * @param client The worker client.
 * @param target The document as the person reviewed it.
 * @param algorithm The algorithm of a DSTU 4145 key.
 * @param left Whether the window was left: nothing more is signed or sent then.
 * @param desk How the document is reached.
 */
export async function signAtDesk(
    client: SigningClient,
    target: Omit<DocumentToSign, "id">,
    algorithm: SignAlgorithm,
    left: () => boolean,
    desk: SigningDesk,
): Promise<void> {
    /**
     * Stops once the window was left.
     */
    function goOn(): void {
        if (left()) {
            throw new SigningCancelledError();
        }
    }

    goOn();
    const session = await desk.takeTurn();
    try {
        goOn();
        const { format } = session.profile;
        const packaging = effectivePackaging(format, session.profile.packaging);
        const level = asLevel(format, session.profile.level);
        const international = Boolean(session.profile.international);
        if (!sameSignature(session.profile, target.signature)) {
            throw new DocumentNotSigned(
                i18n._(msg`Формат підпису змінили після того, як Ви переглянули перелік. Відкрийте документ і підпишіть його окремо.`),
            );
        }

        // A personal key must not answer for a seal, nor the seal for a personal signature: the person was told what they do.
        if (Boolean(session.seal) !== Boolean(target.seal)) {
            throw new DocumentNotSigned(i18n._(msg`Маршрут документа змінився. Відкрийте документ ще раз.`));
        }

        const data = await readDocument(desk.fileUrl, target.sha256);
        goOn();
        const previous = await readPrevious(desk, session);
        goOn();
        await client.init();
        const signed = await client.sign(
            format,
            packaging,
            level,
            algorithm,
            [{ name: target.fileName, data }],
            previous && isCumulative(format) ? { data: previous, signatures: session.signatureCount } : null,
            international,
        );
        goOn();
        await desk.upload({
            format,
            packaging,
            level,
            keyMedia: "File",
            signature: new File([signed.signature], signatureFileName(format, [target.fileName]), { type: "application/octet-stream" }),
            baseSignatureId: previous && isCumulative(format) ? session.baseSignatureId : null,
        });
    } finally {
        desk.giveUp();
    }
}

/**
 * Tells whether two signatures of a route are the same.
 * @param one The first.
 * @param other The second.
 * @returns Whether the format, the packaging, the level and the recipients agree.
 */
function sameSignature(one: SignatureProfileDto, other: SignatureProfileDto): boolean {
    return (
        one.format === other.format &&
        one.packaging === other.packaging &&
        one.level === other.level &&
        Boolean(one.international) === Boolean(other.international)
    );
}

/**
 * Loads the file of a document and compares it with the registered checksum.
 * @param url The address of the file.
 * @param registered The registered SHA-256.
 * @returns The bytes to sign.
 */
async function readDocument(url: string, registered: string): Promise<ArrayBuffer> {
    const buffer = await readFileBytes(url).catch(() => {
        throw new DocumentNotSigned(i18n._(msg`Не вдалося завантажити файл документа. Спробуйте ще раз.`));
    });
    if (buffer.byteLength > maxDataBytes) {
        throw new DocumentNotSigned(
            i18n._(msg`Файл завеликий для підписання у браузері (понад 25 МБ). Попросіть автора замінити його меншим.`),
        );
    }

    if ((await sha256(buffer)) !== registered.toLowerCase()) {
        throw new DocumentNotSigned(
            i18n._(msg`Контрольна сума файлу не збігається із зареєстрованою, тому підписати його не можна. Повідомте адміністратора.`),
        );
    }

    return buffer;
}

/**
 * Loads the signed version the signature is added to and compares it with its registered checksum.
 * @param desk How the document is reached.
 * @param session The signing session.
 * @returns The bytes, or null when the document itself is signed.
 */
async function readPrevious(desk: SigningDesk, session: SigningSessionDto): Promise<ArrayBuffer | null> {
    if (!session.baseSignatureId) {
        return null;
    }

    const buffer = await readFileBytes(desk.versionUrl(session.baseSignatureId)).catch(() => {
        throw new DocumentNotSigned(i18n._(msg`Не вдалося завантажити останню підписану версію документа. Спробуйте ще раз.`));
    });
    if ((await sha256(buffer)) !== (session.baseSha256 ?? "").toLowerCase()) {
        throw new DocumentNotSigned(
            i18n._(
                msg`Останню підписану версію змінено після підписання: її контрольна сума не збігається із зареєстрованою, тому підписати її не можна. Повідомте адміністратора.`,
            ),
        );
    }

    return buffer;
}
