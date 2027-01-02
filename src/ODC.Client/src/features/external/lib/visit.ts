import { ApiError } from "@/shared/api/problem";
import type { ExternalDocumentDto, SigningSessionDto } from "@/shared/api/schema";
import { SigningCancelledError, type SignAlgorithm, type SigningClient } from "@/shared/signing/client";
import { signAtDesk, type SigningDesk } from "@/shared/signing/documentSignature";
import { fromBase64, statementText, toBase64 } from "@/shared/signing/taxNumberConfirmation";
import { externalFileUrl, externalSignedFileUrl, externalSigningApi } from "@/features/external/api/externalSigningApi";
import type { Presence } from "./presence";

/** How often a taken turn is asked for again. */
const turnPause = 5_000;

/** The name the statement is signed under (inside the signature it names nothing the server reads). */
const statementName = "odc-external-signer.txt";

/**
 * Tells whether a failure means that the visit is over: the invitation ended, or nothing was done for half an hour.
 * @param failure The failure.
 * @returns Whether the code has to be entered again.
 */
export function endsVisit(failure: unknown): boolean {
    return failure instanceof ApiError && (failure.status === 401 || failure.code === "invitation_unavailable");
}

/**
 * Proves that the invitation was sent to the owner of the key: the server's statement is shown whole, and only after the
 * person agreed the key signs exactly those bytes as an enveloped CAdES signature, which the server verifies.
 * @param client The worker client that holds the key.
 * @param algorithm The algorithm of a DSTU 4145 key.
 * @param approve Shows the statement and waits for the answer.
 * @param left Whether the page was left: nothing is signed or sent then.
 * @returns Whether the person proved it (false when they declined the statement: nothing was signed).
 */
export async function proveIdentity(
    client: SigningClient,
    algorithm: SignAlgorithm,
    approve: (text: string) => Promise<boolean>,
    left: () => boolean,
): Promise<boolean> {
    const { challenge, data } = await externalSigningApi.challenge();
    const bytes = fromBase64(data);
    const text = statementText(bytes);
    if (left() || !(await approve(text)) || left()) {
        return false;
    }

    await client.init();
    const signed = await client.sign("CAdES", "Enveloped", "BES", algorithm, [{ name: statementName, data: bytes.buffer }], null);
    if (left()) {
        return false;
    }

    await externalSigningApi.identify(challenge, toBase64(signed.signature));
    return true;
}

/**
 * Signs the document of a visit as the person reviewed it, by the steps and the checks of the cabinet's own signers.
 * @param client The worker client that holds the key.
 * @param document The document as it was shown.
 * @param algorithm The algorithm of a DSTU 4145 key.
 * @param presence Whether the page is still open.
 * @param onWaiting Tells that another signer holds the turn, or no longer does.
 * @param releaseKey Lets the key go.
 */
export async function signInvited(
    client: SigningClient,
    document: ExternalDocumentDto,
    algorithm: SignAlgorithm,
    presence: Presence,
    onWaiting: (waiting: boolean) => void,
    releaseKey: () => void,
): Promise<void> {
    let desk: SigningDesk | null = null;
    const left = presence.begin(() => desk?.giveUp());
    desk = externalDesk(left, onWaiting, releaseKey);
    await signAtDesk(
        client,
        { fileName: document.fileName, sha256: document.fileSha256, signature: document.signature },
        algorithm,
        left,
        desk,
    );
}

/**
 * Takes the turn to sign, waiting for it while another signer holds it.
 * @param left Whether the page was left.
 * @param onWaiting Tells that another signer holds the turn, or no longer does.
 * @returns The signing session.
 */
export async function waitForTurn(left: () => boolean, onWaiting: (waiting: boolean) => void): Promise<SigningSessionDto> {
    for (;;) {
        try {
            const session = await externalSigningApi.takeTurn();
            onWaiting(false);
            return session;
        } catch (failure) {
            if (!(failure instanceof ApiError && failure.code === "signing_turn")) {
                throw failure;
            }
        }

        onWaiting(true);
        await new Promise((resolve) => setTimeout(resolve, turnPause));
        if (left()) {
            throw new SigningCancelledError();
        }
    }
}

/**
 * How the document of a visit is reached while it is signed. The turn is waited for while another signer holds it, and
 * the key is released before the signature is sent.
 * @param left Whether the page was left.
 * @param onWaiting Tells that another signer holds the turn, or no longer does.
 * @param releaseKey Lets the key go.
 * @returns The desk.
 */
function externalDesk(left: () => boolean, onWaiting: (waiting: boolean) => void, releaseKey: () => void): SigningDesk {
    let held = false;
    return {
        fileUrl: externalFileUrl,
        versionUrl: () => externalSignedFileUrl,
        takeTurn: async () => {
            const session = await waitForTurn(left, onWaiting);
            held = true;
            return session;
        },
        upload: async (body) => {
            releaseKey();
            await externalSigningApi.sign(body);
            held = false;
        },
        giveUp: () => {
            if (held) {
                held = false;
                externalSigningApi.giveUpTurn().catch(() => undefined);
            }
        },
    };
}
