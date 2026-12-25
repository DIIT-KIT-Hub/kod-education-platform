import { i18n } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { api } from "@/shared/api/client";
import { toFormData } from "@/shared/api/formData";
import { apiUrl } from "@/shared/api/organization";
import { unwrap } from "@/shared/api/problem";
import type { SignatureProfileDto, SigningSessionDto } from "@/shared/api/schema";
import { readFileBytes } from "@/shared/lib/download";
import { SigningCancelledError, type SignAlgorithm, type SigningClient } from "./client";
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
        void api
            .DELETE("/api/v1/documents/{id}/signing-session", { params: { path: { id } }, keepalive: true })
            .catch(() => undefined);
    }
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
    /**
     * Stops once the window was left.
     */
    function goOn(): void {
        if (left()) {
            throw new SigningCancelledError();
        }
    }

    goOn();
    const session = await unwrap(api.POST("/api/v1/documents/{id}/signing-session", { params: { path: { id: target.id } } }));
    turn.take(target.id);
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

        const data = await readDocument(target);
        goOn();
        const previous = await readPrevious(target.id, session);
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
        await unwrap(
            api.POST("/api/v1/documents/{id}/signatures", {
                params: { path: { id: target.id } },
                body: {
                    format,
                    packaging,
                    level,
                    keyMedia: "File",
                    signature: new File([signed.signature], signatureFileName(format, [target.fileName]), {
                        type: "application/octet-stream",
                    }),
                    baseSignatureId: previous && isCumulative(format) ? session.baseSignatureId : null,
                },
                bodySerializer: toFormData,
            }),
        );
        turn.end();
    } finally {
        turn.giveUp();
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
 * @param target The document.
 * @returns The bytes to sign.
 */
async function readDocument(target: DocumentToSign): Promise<ArrayBuffer> {
    const buffer = await readFileBytes(apiUrl(`/api/v1/documents/${target.id}/file`)).catch(() => {
        throw new DocumentNotSigned(i18n._(msg`Не вдалося завантажити файл документа.`));
    });
    if (buffer.byteLength > maxDataBytes) {
        throw new DocumentNotSigned(i18n._(msg`Файл завеликий для підписання у браузері (понад 25 МБ).`));
    }

    if ((await sha256(buffer)) !== target.sha256.toLowerCase()) {
        throw new DocumentNotSigned(
            i18n._(
                msg`Контрольна сума файлу не збігається із зареєстрованою, тому підписати його не можна. Повідомте адміністратора.`,
            ),
        );
    }

    return buffer;
}

/**
 * Loads the signed version the signature is added to and compares it with its registered checksum.
 * @param documentId The document.
 * @param session The signing session.
 * @returns The bytes, or null when the document itself is signed.
 */
async function readPrevious(documentId: string, session: SigningSessionDto): Promise<ArrayBuffer | null> {
    if (!session.baseSignatureId) {
        return null;
    }

    const buffer = await readFileBytes(apiUrl(`/api/v1/documents/${documentId}/signatures/${session.baseSignatureId}/file`)).catch(() => {
        throw new DocumentNotSigned(i18n._(msg`Не вдалося завантажити останню підписану версію документа.`));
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
