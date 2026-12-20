import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { apiUrl } from "@/shared/api/organization";
import { Archive, BadgeCheck, Download, FileCheck2, FileText, MonitorSmartphone, RefreshCw, Signature } from "lucide-react";
import { useEffect, useEffectEvent, useRef, useState, type ReactNode } from "react";
import { api } from "@/shared/api/client";
import { toFormData } from "@/shared/api/formData";
import { ApiError, describeError, unwrap } from "@/shared/api/problem";
import type { SigningSessionDto } from "@/shared/api/schema";
import { formatDateTime, formatFileSize } from "@/shared/i18n/format";
import { saveBlob } from "@/shared/lib/download";
import { revealTop } from "@/shared/lib/reveal";
import { profileKeys, profileQuery } from "@/shared/session/profile";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { Checkbox } from "@/shared/ui/Checkbox";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { FileDrop } from "@/shared/ui/FileDrop";
import { Icon } from "@/shared/ui/Icon";
import { Progress } from "@/shared/ui/Progress";
import { toast } from "@/shared/ui/Toast";
import { Wizard } from "@/shared/ui/Wizard";
import {
    SigningCancelledError,
    SigningClient,
    type SignFile,
    type KeyOwner,
    type SignAlgorithm,
    type SignFormat,
    type SignLevel,
    type SignPackaging,
    type SignResult,
} from "./client";
import {
    algorithms,
    asLevel,
    availableFormats,
    defaultAlgorithm,
    defaultLevel,
    effectivePackaging,
    formats,
    isContainer,
    isXmlFile,
    levelName,
    maxDataBytes,
    packagingProblem,
    packagings,
    preferredFormat,
    recommendedFormat,
    sha256,
    signatureFileName,
    signatureKind,
    type FixedParameters,
} from "./formats";
import { KeyPanel, OwnerCard } from "./KeyPanel";
import { isCumulative } from "./previousVersion";
import { AlgorithmField, SignatureChoice } from "./SignatureChoice";
import { SignatureReport } from "./SignatureReport";
import { confirmTaxNumber, TaxNumberStatementDeclined, TaxNumberStatementUnreadable } from "./taxNumberConfirmation";
import { TaxNumberStatement } from "./TaxNumberStatement";
import { TaxNumberStatus } from "./TaxNumberStatus";
import type { ProtocolFile, ProtocolInput } from "./signatureRows";
import styles from "./Signing.module.css";
import { saveSignedFile, signedFileKeys, signedFileLimitsQuery } from "./signedFiles";

/**
 * What is signed: a stored document (its file is downloaded and checked, the signature is uploaded) or local files
 * (nothing leaves the device unless the user chooses to keep a copy in the cabinet; the result is offered for download).
 */
export type SigningTarget =
    | { readonly kind: "files" }
    | {
          readonly kind: "document";
          readonly documentId: string;
          readonly title: string;
          readonly fileName: string;
          /** The SHA-256 the server registered for the file. */
          readonly sha256: string;
      };

/**
 * Props of {@link SigningWizard}.
 */
export interface SigningWizardProps {
    /** What is signed. */
    readonly target: SigningTarget;
    /** Whether the panel is shown (the signing dialog is open): the turn to sign is held only while it is. */
    readonly active: boolean;
    /** Called while the signature is being made and uploaded (the dialog must not close then). */
    readonly onBusyChange?: (busy: boolean) => void;
    /** Called after a document signature was stored. */
    readonly onSigned?: () => void;
}

/**
 * A file to sign.
 */
interface DataFile {
    readonly name: string;
    readonly size: number;
    /** A local file (read when signing). */
    readonly file?: File;
    /** The downloaded document. */
    readonly buffer?: ArrayBuffer;
}

/**
 * The state of the data step of a document.
 */
type DataState =
    | { readonly kind: "idle" }
    | { readonly kind: "loading" }
    | { readonly kind: "waiting"; readonly detail: string }
    | { readonly kind: "ready"; readonly signatures: number | null }
    | { readonly kind: "error"; readonly message: string }
    | { readonly kind: "failed" };

/**
 * What became of the copy in the cabinet: kept in "My signed files", not asked for (the signature is only on this
 * device), or refused with the reason.
 */
type CopyOutcome = { readonly kind: "kept" } | { readonly kind: "none" } | { readonly kind: "failed"; readonly reason: string };

/**
 * A signature of local files, offered for download.
 */
interface FilesResult {
    readonly signed: SignResult;
    readonly fileName: string;
    readonly summary: string;
    /** What became of the copy in the cabinet. */
    readonly copy: CopyOutcome;
}

/**
 * Verifies a signature the wizard just made, as Дія does before it shows the result: the worker reads it back with the
 * IIT library, so the page shows every signer's details and offers the protocol. A failure only leaves the details out:
 * the signature was made, and a document's was verified by the server.
 * @param client The worker (it needs no key to verify).
 * @param signed The signature.
 * @param fileName The name of the signed file.
 * @param data The files that were signed (their names and sizes for the protocol).
 * @param beside Copies of the files a detached signature is verified against (empty for the other kinds).
 * @returns What the report shows, or null.
 */
async function verifySigned(
    client: SigningClient,
    signed: SignResult,
    fileName: string,
    data: readonly ProtocolFile[],
    beside: readonly SignFile[],
): Promise<ProtocolInput | null> {
    try {
        await client.init();
        const result = await client.verify([{ name: fileName, data: signed.signature.slice().buffer }, ...beside]);
        return {
            result,
            signatureFile: { name: fileName, size: signed.signature.byteLength },
            dataFiles: data,
            createdAt: new Date(signed.signedAt),
        };
    } catch {
        return null;
    }
}

/**
 * Waits.
 * @param ms Milliseconds.
 * @returns Resolves after the delay.
 */
function delay(ms: number): Promise<void> {
    return new Promise((resolve) => setTimeout(resolve, ms));
}

/**
 * A failure of the document step with a message of its own. A file the browser refuses to sign (too large, another
 * checksum) is a check result shown in the step; a failed load is a toast like every other failed load.
 */
class DataStepError extends Error {
    /**
     * Creates the error.
     * @param message The message for the user (translated).
     * @param rejected Whether the file was refused (shown in the step) rather than not loaded.
     */
    constructor(
        message: string,
        readonly rejected: boolean,
    ) {
        super(message);
    }
}

/**
 * Downloads a document file or one of its signed versions.
 * @param url The API address.
 * @returns The bytes.
 */
async function download(url: string): Promise<ArrayBuffer> {
    const response = await fetch(url, { credentials: "same-origin" });
    if (!response.ok) {
        throw new ApiError(response.status, String(response.status), "");
    }

    return response.arrayBuffer();
}

/**
 * The signing wizard: 1) the data, 2) the signature parameters, 3) the key and the signature. The key is read only on
 * the last step, right before signing, so the private key spends as little time in memory as possible; it is released
 * after signing, when the user goes back, when the panel is hidden and when the page goes away. The key file and the
 * password go only to the Web Worker.
 *
 * For a document the browser checks the SHA-256 of the file against the registered one, takes the turn to sign
 * (waiting while another signer of a parallel route holds it), adds the signature to the newest signed version in the
 * cumulative formats (CAdES, PAdES, ASiC-E; in XAdES and ASiC-S every signer signs the document itself) and renews the
 * turn right before signing.
 * @param props The props.
 * @returns The wizard.
 */
export function SigningWizard({ target, active, onBusyChange, onSigned }: SigningWizardProps) {
    const { t } = useLingui();
    const [client] = useState(() => new SigningClient());
    const documentMode = target.kind === "document";
    const [round, setRound] = useState(0);
    const [files, setFiles] = useState<readonly DataFile[]>([]);
    const [data, setData] = useState<DataState>({ kind: documentMode ? "loading" : "idle" });
    const [session, setSession] = useState<SigningSessionDto | null>(null);
    const previous = useRef<ArrayBuffer | null>(null);
    const attempt = useRef(0);
    // Whether this panel holds the turn to sign on the server (set the moment the server grants it, before the state follows).
    const turnTaken = useRef(false);
    const shown = useRef(active);
    // Files are signed in the recommended format unless the user chooses otherwise: ASiC-E with its default level.
    const [format, setFormat] = useState<SignFormat>(recommendedFormat);
    const [packaging, setPackaging] = useState<SignPackaging>("Detached");
    const [level, setLevel] = useState<SignLevel>(defaultLevel(recommendedFormat));
    const [algorithm, setAlgorithm] = useState<SignAlgorithm>(defaultAlgorithm);
    const [owner, setOwner] = useState<KeyOwner | null>(null);
    const [keyRound, setKeyRound] = useState(0);
    // Whether the signature is being made and sent: the owner's card stays on the screen all that time.
    const [signing, setSigning] = useState(false);
    const root = useRef<HTMLDivElement>(null);
    const keyArea = useRef<HTMLDivElement>(null);
    const [filesResult, setFilesResult] = useState<FilesResult | null>(null);
    const queries = useQueryClient();
    const [documentSigned, setDocumentSigned] = useState(false);
    // The verification of what was just signed: the signers' details and the protocol of the result.
    const [report, setReport] = useState<ProtocolInput | null>(null);

    const names = files.map((file) => file.name);
    // A document is signed as its route asks: the author chose the format, the packaging and the level.
    const fixed: FixedParameters | null =
        documentMode && session
            ? {
                  format: session.profile.format,
                  packaging: session.profile.packaging,
                  level: asLevel(session.profile.format, session.profile.level),
              }
            : null;
    const available = availableFormats(names, fixed);
    // XAdES puts the signature inside the signed file (enveloped) only for one XML file.
    const xml = files.length === 1 && files.every((file) => isXmlFile(file.name, file.file?.type));
    const chosenFormat = preferredFormat(format, available);
    const chosenPackaging = fixed ? fixed.packaging : effectivePackaging(chosenFormat, packaging);
    // XAdES enveloped puts the signature inside the one XML document signed: anything else is refused here, as Дія
    // refuses it, and never signed detached behind the user's back.
    const packagingIssue = fixed ? null : packagingProblem(chosenFormat, chosenPackaging, files.length, xml);
    const formatInfo = formats.find((info) => info.id === chosenFormat);
    const integrityOk = !documentMode || data.kind === "ready";
    const chosenLevel = fixed ? fixed.level : asLevel(chosenFormat, level);
    const summaryFormat = formatInfo?.title ?? chosenFormat;
    const packagingTitle = packagings.find((item) => item.id === chosenPackaging)?.title;
    // «Тип підпису»: detached or enveloped for CAdES and XAdES, the signature inside for ASiC; PAdES has none.
    const summaryType = formatInfo?.packaging
        ? packagingTitle
            ? t(packagingTitle)
            : chosenPackaging
        : isContainer(chosenFormat)
          ? signatureKind(chosenFormat, chosenLevel)
          : null;
    const summaryLevel = levelName(chosenFormat, chosenLevel);
    const algorithmTitle = algorithms.find((item) => item.id === algorithm)?.title;
    const summaryAlgorithm = algorithmTitle ? t(algorithmTitle) : algorithm;

    // A copy in the cabinet only when the user asks for it: the limits are read then, and nothing is uploaded that the
    // server would refuse for its format or size.
    const [keepCopy, setKeepCopy] = useState(false);
    // The statement binding the taxpayer number while it waits for the person's answer (review R2-W02).
    const [statement, setStatement] = useState<{ readonly text: string; readonly answer: (agreed: boolean) => void } | null>(null);
    // Whether the taxpayer number is there and bound is told above the steps (TaxNumberStatus); a copy of files needs it.
    const profile = useQuery(profileQuery);
    // Without a taxpayer number the cabinet keeps no copy, so the choice is not offered at all.
    const offersCopy = !documentMode && Boolean(profile.data?.taxNumber);
    const limits = useQuery({ ...signedFileLimitsQuery(), enabled: offersCopy && keepCopy });
    const totalSize = files.reduce((sum, file) => sum + file.size, 0);
    const keepBlocked = copyRefusal();
    const keep = offersCopy && keepCopy && keepBlocked === null;

    /**
     * Why a copy of this signature cannot be kept in the cabinet (an account without a taxpayer number is not offered one): several files
     * outside XAdES and ASiC-E, files over the limits or the user's free space (the server verifies every format the wizard offers).
     * @returns The reason, or null when it can be kept.
     */
    function copyRefusal(): string | null {
        if (files.length > 1 && chosenFormat !== "AsicE" && chosenFormat !== "XAdES") {
            return t`Підпис кількох файлів кабінет зберігає лише у форматі XAdES або в контейнері ASiC-E.`;
        }

        const known = limits.data;
        if (!known) {
            return null;
        }

        if (files.length > known.maxFiles || totalSize > known.maxFilesBytes) {
            const most = formatFileSize(known.maxFilesBytes);
            return t`Файли завеликі для збереження в кабінеті: разом не більше ${most}.`;
        }

        // The signature holds or names the files, so the copy takes at least their size.
        const free = Math.max(0, known.quotaBytes - known.usedBytes);
        if (totalSize > free) {
            const left = formatFileSize(free);
            return t`Місця для Ваших підписаних файлів не вистачає: вільно ${left}. Видаліть непотрібні файли в розділі «Мої підписані файли».`;
        }

        return null;
    }

    /**
     * Releases the key in the worker and clears the key form. Always asks the worker to release it, even when no key is
     * shown yet: a key being read right now is released too (the key panel of the old round drops its result).
     */
    function forget(): void {
        setOwner(null);
        setKeyRound((value) => value + 1);
        client.resetKey().catch(() => undefined);
    }

    // The owner's card takes the place of a longer form (and the form the card's), so its start would be above the
    // window: it is brought into view, and the focus goes with it (the pressed button is gone).
    const keyShown = useRef<KeyOwner | null>(null);
    useEffect(() => {
        const changed = keyShown.current !== owner;
        keyShown.current = owner;
        const area = keyArea.current;
        // Not when the step or the window was left: the key is released then, and nobody looks at the form.
        if (changed && area && !area.closest("[hidden], dialog:not([open])")) {
            area.focus({ preventScroll: true });
            revealTop(area);
        }
    }, [owner]);

    // Another round of files starts from the first step again.
    useEffect(() => {
        if (round > 0) {
            revealTop(root.current);
        }
    }, [round]);

    /**
     * Takes the turn to sign and loads the version to add the signature to. While another signer holds the turn, waits
     * and asks again every few seconds (only while the panel is shown).
     */
    async function prepareSession(): Promise<void> {
        if (target.kind !== "document") {
            return;
        }

        const current = ++attempt.current;
        setSession(null);
        setData({ kind: "loading" });
        let fresh: SigningSessionDto;
        for (;;) {
            try {
                fresh = await unwrap(api.POST("/api/v1/documents/{id}/signing-session", { params: { path: { id: target.documentId } } }));
                turnTaken.current = true;
                break;
            } catch (failure) {
                if (current !== attempt.current) {
                    return;
                }

                // Without a taxpayer number in the account the server would refuse the signature: say so in the step,
                // before the key is read.
                if (failure instanceof ApiError && failure.code === "tax_number_required") {
                    throw new DataStepError(failure.detail || t`Попросіть адміністратора внести РНОКПП у Вашу картку працівника.`, true);
                }

                if (failure instanceof ApiError && failure.code === "signing_turn") {
                    setData({ kind: "waiting", detail: failure.detail });
                    await delay(5000);
                    if (current !== attempt.current || !shown.current) {
                        return;
                    }

                    continue;
                }

                throw failure;
            }
        }

        if (current !== attempt.current) {
            return;
        }

        previous.current = null;
        if (fresh.baseSignatureId) {
            const buffer = await download(apiUrl(`/api/v1/documents/${target.documentId}/signatures/${fresh.baseSignatureId}/file`)).catch(
                () => {
                    throw new DataStepError(t`Не вдалося завантажити останню підписану версію документа.`, false);
                },
            );
            if ((await sha256(buffer)) !== (fresh.baseSha256 ?? "").toLowerCase()) {
                throw new DataStepError(
                    t`Контрольна сума останньої підписаної версії не збігається з зареєстрованою: її змінено після підписання. Підписання заборонено.`,
                    true,
                );
            }

            previous.current = buffer;
        }

        if (current === attempt.current) {
            setSession(fresh);
            setData({ kind: "ready", signatures: fresh.baseSignatureId ? fresh.signatureCount : null });
        }
    }

    /**
     * Gives up the turn to sign (the panel was hidden without signing).
     */
    function endSession(): void {
        attempt.current++;
        if (target.kind === "document" && (turnTaken.current || session)) {
            turnTaken.current = false;
            setSession(null);
            void api
                .DELETE("/api/v1/documents/{id}/signing-session", { params: { path: { id: target.documentId } }, keepalive: true })
                .catch(() => undefined);
        }
    }

    /**
     * Shows the panel: loads the library and, for a document, its file (once) and the turn to sign (every time).
     */
    const activate = useEffectEvent(() => {
        shown.current = true;
        client.init().catch((failure: unknown) => {
            // Leaving the page (the tab "Перевірити") while the library loads is no failure.
            if (!(failure instanceof SigningCancelledError)) {
                toast(describeError(failure, t`Не вдалося завантажити бібліотеку підпису.`), { tone: "error" });
            }
        });
        if (target.kind !== "document" || documentSigned) {
            return;
        }

        const fail = (failure: unknown) => {
            if (failure instanceof DataStepError && failure.rejected) {
                setData({ kind: "error", message: failure.message });
                return;
            }

            setData({ kind: "failed" });
            const message =
                failure instanceof DataStepError ? failure.message : describeError(failure, t`Не вдалося розпочати підписання.`);
            toast(message, { tone: "error" });
        };
        if (files.length > 0) {
            prepareSession().catch(fail);
            return;
        }

        download(apiUrl(`/api/v1/documents/${target.documentId}/file`))
            .catch(() => {
                throw new DataStepError(t`Не вдалося завантажити файл документа.`, false);
            })
            .then(async (buffer) => {
                if (buffer.byteLength > maxDataBytes) {
                    throw new DataStepError(t`Файл завеликий для підписання у браузері (понад 25 МБ).`, true);
                }

                if ((await sha256(buffer)) !== target.sha256.toLowerCase()) {
                    throw new DataStepError(t`Контрольна сума файлу не збігається з зареєстрованою. Підписання заборонено.`, true);
                }

                setFiles([{ name: target.fileName, size: buffer.byteLength, buffer }]);
                await prepareSession();
            })
            .catch(fail);
    });

    /**
     * Hides the panel: the key and the turn to sign are released; the data and the parameters stay.
     */
    const deactivate = useEffectEvent(() => {
        shown.current = false;
        forget();
        endSession();
    });

    useEffect(() => {
        if (!active) {
            return;
        }

        // Started as a task, not in the effect body: activation updates state (loading, the turn to sign).
        const timer = setTimeout(activate, 0);
        window.addEventListener("pagehide", deactivate);
        return () => {
            clearTimeout(timer);
            window.removeEventListener("pagehide", deactivate);
            deactivate();
        };
    }, [active]);

    // Leaving the page wipes every key the worker held.
    useEffect(
        () => () => {
            client.dispose();
        },
        [client],
    );

    /**
     * Shows the statement binding the taxpayer number whole and waits for the person's answer (reviews R2-W02, R3-W06,
     * R6-W01): the key signs it only after they agreed.
     * @param text The statement, exactly as it will be signed.
     * @returns Whether the person agreed to sign it.
     */
    function approveStatement(text: string): Promise<boolean> {
        return new Promise((resolve) => {
            setStatement({
                text,
                answer: (agreed) => {
                    setStatement(null);
                    resolve(agreed);
                },
            });
        });
    }

    /**
     * Reads the state of the taxpayer number again when the server saw another one than the page shows: the number was
     * taken off the account, or the server issues no statement until the person proves their address (review R2-Y01).
     * The strip above the steps then says so and leads to the profile.
     * @param failure The failure of the confirmation.
     */
    function noteTaxNumberState(failure: unknown): void {
        if (failure instanceof ApiError && (failure.code === "email_unconfirmed" || failure.code === "tax_number_required")) {
            void queries.invalidateQueries({ queryKey: profileKeys.all });
        }
    }

    /**
     * Tells why the statement binding the taxpayer number was not signed, when that is why signing stopped.
     * @param failure The failure.
     * @param declined The text for a statement the person declined.
     * @returns The text, or null for any other failure.
     */
    function statementProblem(failure: unknown, declined: string): string | null {
        if (failure instanceof TaxNumberStatementDeclined) {
            return declined;
        }

        if (failure instanceof TaxNumberStatementUnreadable) {
            return t`Заяву про РНОКПП не вдалося показати саме такою, якою її буде підписано, тому її не підписано.`;
        }

        return null;
    }

    /**
     * Signs with the key read on the last step and, for a document, uploads the signature.
     */
    async function sign(): Promise<void> {
        setSigning(true);
        try {
            await signData();
        } finally {
            setSigning(false);
        }
    }

    /**
     * Makes the signature, lets the key go and stores or offers the result (the work of {@link sign}).
     */
    async function signData(): Promise<void> {
        // Every precondition is checked again here instead of trusting the state of the buttons.
        if (!owner || files.length === 0 || !integrityOk) {
            toast(t`Не всі кроки завершено.`, { tone: "warning" });
            return;
        }

        const fileName = signatureFileName(chosenFormat, names);
        let signed: SignResult;
        let originals: File[] = [];
        let dataFiles: ProtocolFile[];
        let beside: SignFile[];
        // Why the cabinet could not bind the number before keeping a copy of files, or null.
        let unconfirmed: string | null = null;
        let released = false;
        try {
            const payload = await Promise.all(
                files.map(async (file) => ({
                    name: file.name,
                    data: file.buffer?.slice(0) ?? (await file.file?.arrayBuffer()) ?? new ArrayBuffer(0),
                })),
            );
            let base: { data: ArrayBuffer; signatures: number } | null = null;
            if (target.kind === "document") {
                // Renew the turn and make sure nobody added a signature since the panel opened.
                const fresh = await unwrap(
                    api.POST("/api/v1/documents/{id}/signing-session", { params: { path: { id: target.documentId } } }),
                );
                turnTaken.current = true;
                if (fresh.baseSignatureId !== (session?.baseSignatureId ?? null)) {
                    await prepareSession();
                    throw new Error(
                        t`Поки Ви підписували, документ підписав інший підписант. Завантажено останню версію — натисніть «Підписати» ще раз.`,
                    );
                }

                base =
                    previous.current && isCumulative(chosenFormat)
                        ? { data: previous.current.slice(0), signatures: fresh.signatureCount }
                        : null;
            }

            if (target.kind === "files" && keep) {
                // Copies for the cabinet, only when the user asked for one: the worker takes the bytes it signs.
                originals = payload.map((item) => new File([item.data.slice(0)], item.name, { type: "application/octet-stream" }));
            }

            dataFiles = payload.map((item) => ({ name: item.name, size: item.data.byteLength }));
            // A detached signature is verified against the files beside it: the worker takes the bytes it signs.
            beside = chosenPackaging === "Detached" ? payload.map((item) => ({ name: item.name, data: item.data.slice(0) })) : [];

            // Whatever the server is to keep (a document's signature, a copy of files) needs the person's number bound
            // to the account by a signature of the server's challenge (review R2-V01): the same key signs it first, once.
            // A document waits for it; a copy of files does not hold the signature back: the files are signed, no copy
            // is sent, and the result says why (the number is taken, the key is another person's, …), never a vaguer
            // refusal of the copy. The statement is shown whole first and signed only when the person agrees to it
            // (review R2-W02); declining signs nothing.
            if (target.kind === "document" || keep) {
                const confirming = confirmTaxNumber(
                    (challenge) => client.init().then(() => client.sign("CAdES", "Enveloped", "BES", algorithm, challenge, null)),
                    approveStatement,
                ).then((boundNow) => {
                    // The number has just been bound: the strip and the profile show it at once.
                    if (boundNow) {
                        void queries.invalidateQueries({ queryKey: profileKeys.all });
                    }
                });
                if (target.kind === "document") {
                    await confirming;
                } else {
                    unconfirmed = await confirming.then(
                        () => null,
                        (failure: unknown) => {
                            noteTaxNumberState(failure);
                            return (
                                statementProblem(failure, t`Ви не підписали заяву про РНОКПП.`) ??
                                describeError(failure, t`Не вдалося підтвердити РНОКПП підписом.`)
                            );
                        },
                    );
                }
            }

            await client.init();
            signed = await client.sign(chosenFormat, chosenPackaging, chosenLevel, algorithm, payload, base);

            // The private key is released before anything is uploaded: a slow or failed upload never keeps it in memory.
            // Its owner's card stays until the result takes its place: the empty key form would look like a failure.
            released = true;
            client.resetKey().catch(() => undefined);
            if (target.kind === "document") {
                await uploadSignature(target.documentId, signed, {
                    format: chosenFormat,
                    packaging: chosenPackaging,
                    level: chosenLevel,
                    fileName,
                    baseSignatureId: base ? (session?.baseSignatureId ?? null) : null,
                });
            }
        } catch (failure) {
            // The signature was made but not stored: the key is gone, so the next try reads it again.
            if (released) {
                forget();
            }

            if (failure instanceof SigningCancelledError) {
                return;
            }

            noteTaxNumberState(failure);
            const refused = statementProblem(failure, t`Ви не підписали заяву про РНОКПП, тому документ не підписано.`);
            if (refused !== null) {
                toast(refused, { tone: failure instanceof TaxNumberStatementDeclined ? "warning" : "error" });
                return;
            }

            toast(describeError(failure, failure instanceof Error && failure.message ? failure.message : t`Не вдалося зберегти підпис.`), {
                tone: "error",
            });
            return;
        }

        let copy: CopyOutcome = { kind: "none" };
        if (unconfirmed !== null) {
            copy = { kind: "failed", reason: unconfirmed };
        } else if (target.kind === "files" && keep) {
            // The cabinet keeps the signature (and the files beside a detached one) in "My signed files" once the
            // server verified it against the files as the user's; it reads the certificate and the time from the
            // signature itself. A refusal still leaves the signed file to download here.
            try {
                await saveSignedFile(new File([signed.signature], fileName, { type: "application/octet-stream" }), originals, {
                    format: chosenFormat,
                    packaging: chosenPackaging,
                    level: chosenLevel,
                });
                copy = { kind: "kept" };
                void queries.invalidateQueries({ queryKey: signedFileKeys.all });
            } catch (failure) {
                copy = { kind: "failed", reason: describeError(failure, t`Не вдалося зберегти підписаний файл у кабінеті.`) };
            }
        }

        setReport(await verifySigned(client, signed, fileName, dataFiles, beside));
        setOwner(null);
        setKeyRound((value) => value + 1);
        if (target.kind === "document") {
            // The stored signature ended the turn on the server.
            turnTaken.current = false;
            attempt.current++;
            setSession(null);
            setDocumentSigned(true);
            onSigned?.();
            return;
        }

        setFilesResult({
            signed,
            fileName,
            summary: `${summaryFormat} · ${summaryLevel} · ${formatDateTime(signed.signedAt)}`,
            copy,
        });
    }

    if (documentSigned) {
        return (
            <SigningResult
                title={t`Документ підписано`}
                text={t`Підпис збережено.`}
                report={report && <SignatureReport input={report} />}
            />
        );
    }

    if (filesResult) {
        return (
            <SigningResult
                title={t`Файл підписано`}
                text={filesResult.summary}
                fileName={filesResult.fileName}
                report={report && <SignatureReport input={report} />}
                note={
                    filesResult.copy.kind === "kept" ? (
                        <p className={styles.resultSaved}>
                            <Icon icon={Archive} />
                            <span>{t`Збережено в розділі «Мої підписані файли» нижче.`}</span>
                        </p>
                    ) : filesResult.copy.kind === "none" ? (
                        <p className={styles.resultSaved}>
                            <Icon icon={MonitorSmartphone} />
                            <span>{t`Підписаний файл є лише на цьому пристрої: завантажте його.`}</span>
                        </p>
                    ) : (
                        <Alert tone="danger" title={t`Файл не збережено в кабінеті`} className={styles.resultAlert}>
                            {filesResult.copy.reason} {t`Завантажте його зараз, щоб не втратити.`}
                        </Alert>
                    )
                }
            >
                <DownloadButton
                    bytes={filesResult.signed.signature}
                    fileName={filesResult.fileName}
                    label={t`Завантажити підписаний файл`}
                />
                <Button
                    variant="ghost"
                    icon={RefreshCw}
                    onClick={() => {
                        setFilesResult(null);
                        setReport(null);
                        setFiles([]);
                        setRound((value) => value + 1);
                    }}
                >
                    {t`Підписати інші файли`}
                </Button>
            </SigningResult>
        );
    }

    const dataStep = documentMode ? (
        <div className={layout.stack}>
            <ul className={styles.files}>
                <li className={styles.file}>
                    <span className={styles.fileIcon}>
                        <Icon icon={FileText} />
                    </span>
                    <span className={styles.fileName}>{target.kind === "document" ? target.fileName : ""}</span>
                </li>
            </ul>
            <div className={layout.stackSm} aria-live="polite">
                {data.kind === "loading" && <Progress />}
                {data.kind === "error" && <Alert tone="danger">{data.message}</Alert>}
                {data.kind === "waiting" && (
                    <>
                        <Alert tone="outline" title={t`Зачекайте своєї черги`}>
                            {data.detail}
                        </Alert>
                        <Progress />
                    </>
                )}
                {data.kind === "ready" && (
                    <>
                        <Alert tone="outline" title={t`Цілісність підтверджено`}>
                            {t`SHA-256 файлу збігається із зареєстрованим у кабінеті.`}
                        </Alert>
                        {data.signatures !== null && (
                            <Alert tone="outline" title={t`Підпис додається до попередніх`}>
                                {t`Документ уже має підписів: ${data.signatures}. Ваш підпис буде додано до того самого файлу, тож у ньому будуть усі підписи.`}
                            </Alert>
                        )}
                    </>
                )}
            </div>
        </div>
    ) : (
        <div className={layout.stack}>
            <FileDrop
                icon={FileText}
                multiple
                title={t`Перетягніть файли або натисніть, щоб обрати`}
                hint={t`До 25 МБ кожен. Для XAdES та ASiC-E можна обрати кілька файлів; для PAdES — PDF.`}
                onFiles={(selected) => {
                    if (selected.some((file) => file.size > maxDataBytes)) {
                        setFiles([]);
                        toast(t`Файли понад 25 МБ не підтримуються.`, { tone: "warning" });
                        return;
                    }

                    setFiles(selected.map((file) => ({ name: file.name, size: file.size, file })));
                }}
            />
            {files.length > 0 && (
                <ul className={styles.files}>
                    {files.map((file) => (
                        <li key={file.name} className={styles.file}>
                            <span className={styles.fileIcon}>
                                <Icon icon={FileText} />
                            </span>
                            <span className={styles.fileName}>{file.name}</span>
                            <span className={styles.fileSize}>{formatFileSize(file.size)}</span>
                        </li>
                    ))}
                </ul>
            )}
        </div>
    );

    const parametersStep = (
        <div className={layout.stack}>
            <SignatureChoice
                offered={available}
                format={chosenFormat}
                packaging={chosenPackaging}
                packagingError={packagingIssue ? t(packagingIssue) : null}
                level={chosenLevel}
                onFormatChange={setFormat}
                onPackagingChange={setPackaging}
                onLevelChange={setLevel}
            >
                <AlgorithmField value={algorithm} onChange={setAlgorithm} />
            </SignatureChoice>
            {offersCopy && (
                <Checkbox
                    checked={keepCopy}
                    onChange={(event) => setKeepCopy(event.currentTarget.checked)}
                    hint={t`Підпис і файли буде надіслано на сервер після підписання: він перевірить підпис і збереже його в розділі «Мої підписані файли». Без цього нічого не залишає Ваш пристрій.`}
                >
                    {t`Зберегти копію в кабінеті`}
                </Checkbox>
            )}
            {offersCopy && keepCopy && keepBlocked !== null && (
                <Alert tone="outline" title={t`Копію не буде збережено`}>
                    {keepBlocked}
                </Alert>
            )}
        </div>
    );

    const keyStep = (
        <div className={layout.stack}>
            <div className={styles.summary}>
                <DescriptionList
                    items={[
                        target.kind === "document" ? [t`Документ`, target.title || target.fileName] : [t`Файли`, names.join(", ")],
                        [t`Формат`, summaryFormat],
                        ...(summaryType === null ? [] : [[t`Тип підпису`, summaryType] as const]),
                        [t`Формат підпису`, summaryLevel],
                        ...(documentMode
                            ? []
                            : [
                                  [t`Алгоритм підпису`, summaryAlgorithm] as const,
                                  [t`Копія в кабінеті`, keep ? t`Зберегти після перевірки сервером` : t`Не зберігати`] as const,
                              ]),
                    ]}
                />
            </div>
            {fixed && (
                <p className={layout.muted}>
                    {isCumulative(fixed.format)
                        ? t`Параметри підпису задав автор маршруту: підписи всіх підписантів збираються в одному файлі. Алгоритм підпису оберіть самі.`
                        : t`Параметри підпису задав автор маршруту: кожен підписант підписує документ окремим файлом підпису. Алгоритм підпису оберіть самі.`}
                </p>
            )}
            {/* A document's signer chooses the algorithm here, before the key is read: the route does not fix it. */}
            {documentMode && <AlgorithmField value={algorithm} onChange={setAlgorithm} />}
            <div ref={keyArea} className={styles.key} tabIndex={-1}>
                {owner ? (
                    <OwnerCard owner={owner} onForget={forget} busy={signing} />
                ) : (
                    <KeyPanel key={keyRound} client={client} onRead={setOwner} />
                )}
            </div>
        </div>
    );

    return (
        <div ref={root} className={layout.stackLg}>
            <TaxNumberStatus target={target.kind} />
            <Wizard
                key={round}
                label={documentMode ? t`Підписання документа` : t`Підписання файлів`}
                onBusyChange={onBusyChange}
                finish={{ text: t`Підписати`, icon: Signature, run: sign }}
                steps={[
                    {
                        id: "data",
                        title: documentMode ? t`Документ` : t`Файли`,
                        description: documentMode
                            ? t`Перевіряємо, що файл не змінювався після реєстрації.`
                            : t`Файли не залишають Ваш пристрій, якщо Ви не збережете копію в кабінеті.`,
                        content: dataStep,
                        complete: integrityOk && files.length > 0,
                    },
                    // A document's route fixes the parameters, so its signer goes straight to the key.
                    ...(documentMode
                        ? []
                        : [
                              {
                                  id: "parameters",
                                  title: t`Параметри`,
                                  description: t`Формат, алгоритм і тип підпису, копія в кабінеті.`,
                                  content: parametersStep,
                                  complete: packagingIssue === null,
                              },
                          ]),
                    {
                        id: "key",
                        title: t`Ключ і підпис`,
                        description: t`Ключ зчитується лише у Вашому браузері; пароль не передається на сервер.`,
                        content: keyStep,
                        complete: owner !== null,
                        // The private key never outlives the step it is needed for.
                        onLeave: () => forget(),
                    },
                ]}
            />
            {statement && <TaxNumberStatement key={statement.text} text={statement.text} onAnswer={statement.answer} />}
        </div>
    );
}

/**
 * Uploads a document signature. The server reads the certificate and the signing time from the signature itself and
 * checks it against the document, so nothing about the key is sent beside it.
 * @param documentId The document.
 * @param signed The signature.
 * @param meta The parameters, the file name and the signed version the signature was added to.
 * @returns Resolves when stored.
 */
async function uploadSignature(
    documentId: string,
    signed: SignResult,
    meta: { format: SignFormat; packaging: SignPackaging; level: SignLevel; fileName: string; baseSignatureId: string | null },
): Promise<void> {
    await unwrap(
        api.POST("/api/v1/documents/{id}/signatures", {
            params: { path: { id: documentId } },
            body: {
                format: meta.format,
                packaging: meta.packaging,
                level: meta.level,
                keyMedia: "File",
                signature: new File([signed.signature], meta.fileName, { type: "application/octet-stream" }),
                baseSignatureId: meta.baseSignatureId,
            },
            bodySerializer: toFormData,
        }),
    );
}

/**
 * Props of {@link SigningResult}.
 */
interface SigningResultProps {
    /** The heading. */
    readonly title: string;
    /** The line under it: the format, level and time. */
    readonly text: string;
    /** The name of the signed file, when there is one to download. */
    readonly fileName?: string;
    /** A note under the file: where it was kept, or why not. */
    readonly note?: ReactNode;
    /** The actions. */
    readonly children?: ReactNode;
    /** What the verification of the signed file tells (after the actions). */
    readonly report?: ReactNode;
}

/**
 * The result shown after a successful signature.
 * @param props The props.
 * @returns The result.
 */
export function SigningResult({ title, text, fileName, note, children, report }: SigningResultProps) {
    const root = useRef<HTMLDivElement>(null);

    // The result replaces the long last step, whose button stands at the bottom.
    useEffect(() => revealTop(root.current), []);

    return (
        <div ref={root} className={styles.result} role="status">
            <span className={styles.resultIcon}>
                <Icon icon={BadgeCheck} size="xl" />
            </span>
            <h3>{title}</h3>
            <p className={styles.resultText}>{text}</p>
            {fileName && (
                <p className={styles.resultFile}>
                    <Icon icon={FileCheck2} />
                    <span>{fileName}</span>
                </p>
            )}
            {note}
            {children && <div className={styles.actions}>{children}</div>}
            {report}
        </div>
    );
}

/**
 * Props of {@link DownloadButton}.
 */
export interface DownloadButtonProps {
    /** The content. */
    readonly bytes: Uint8Array<ArrayBuffer>;
    /** The file name. */
    readonly fileName: string;
    /** The button's text; by default "download" with the file name. */
    readonly label?: string;
}

/**
 * Offers bytes made in the browser as a file download; the object address is made on the click and let go soon after,
 * so a closed window holds no copy of the signature.
 * @param props The props.
 * @returns The button.
 */
export function DownloadButton({ bytes, fileName, label }: DownloadButtonProps) {
    const { t } = useLingui();

    return (
        <Button icon={Download} onClick={() => saveBlob(new Blob([bytes], { type: "application/octet-stream" }), fileName)}>
            {label ?? t`Завантажити ${fileName}`}
        </Button>
    );
}
