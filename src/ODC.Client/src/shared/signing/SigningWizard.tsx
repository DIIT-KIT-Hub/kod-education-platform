import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { apiUrl } from "@/shared/api/organization";
import {
    Archive,
    Award,
    BadgeCheck,
    Download,
    Eye,
    FileCheck2,
    FileText,
    MonitorSmartphone,
    RefreshCw,
    Signature,
    SlidersHorizontal,
    X,
} from "lucide-react";
import { useEffect, useEffectEvent, useRef, useState, type ReactNode } from "react";
import { api } from "@/shared/api/client";
import { toFormData } from "@/shared/api/formData";
import { ApiError, describeError, unwrap } from "@/shared/api/problem";
import type { SigningSessionDto } from "@/shared/api/schema";
import { formatDateTime, formatFileSize } from "@/shared/i18n/format";
import { readFileBytes, saveBlob } from "@/shared/lib/download";
import { revealTop } from "@/shared/lib/reveal";
import { useUnsavedChanges } from "@/shared/lib/unsavedChanges";
import { previewKind } from "@/shared/preview/fileContent";
import { FilePreviewDialog } from "@/shared/preview/FilePreviewDialog";
import { profileKeys, profileQuery } from "@/shared/session/profile";
import { hasPermission, Permissions, useAuthContext } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Checkbox } from "@/shared/ui/Checkbox";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { Disclosure } from "@/shared/ui/Disclosure";
import { FileDrop } from "@/shared/ui/FileDrop";
import { Icon } from "@/shared/ui/Icon";
import { Progress } from "@/shared/ui/Progress";
import { toast } from "@/shared/ui/Toast";
import { Wizard } from "@/shared/ui/Wizard";
import {
    SigningCancelledError,
    SigningClient,
    visitorSources,
    type SignFile,
    type KeyOwner,
    type SignAlgorithm,
    type SignFormat,
    type SignLevel,
    type SignPackaging,
    type SignResult,
} from "./client";
import { internationalCertificate } from "./certificates";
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
    signatureName,
    type FixedParameters,
} from "./formats";
import { InternationalKeyAlert } from "./InternationalKeyAlert";
import { useKeyIdleLimit } from "./keyIdle";
import { KeyPanel, OwnerCard } from "./KeyPanel";
import { isCumulative } from "./previousVersion";
import { SealNote } from "./SealNote";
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
    | {
          readonly kind: "files";
          /** Whether a person without an account signs: the cabinet is asked nothing about them and keeps no copy. */
          readonly visitor?: boolean;
      }
    | {
          readonly kind: "document";
          readonly documentId: string;
          readonly title: string;
          readonly fileName: string;
          /** The SHA-256 the server registered for the file. */
          readonly sha256: string;
          /** Whether the file is a PDF, which the signer may read in the window. */
          readonly isPdf: boolean;
          /** Whether the route asks for the seal of the organization instead of the person's signature. */
          readonly seal?: boolean;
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
 * The state of the document to sign: its file is loaded and checked, then the turn to sign is taken.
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
 * A failure to open the document with a message of its own. A file the browser refuses to sign (too large, another
 * checksum) is a check result shown in the window; a failed load is a toast like every other failed load.
 */
class DataStepError extends Error {
    /**
     * Creates the error.
     * @param message The message for the user (translated).
     * @param rejected Whether the file was refused (shown in the window) rather than not loaded.
     */
    constructor(
        message: string,
        readonly rejected: boolean,
    ) {
        super(message);
    }
}

/**
 * The signing wizard. Local files take three steps: 1) the files, 2) the signature parameters, 3) the key and the
 * signature. A document takes one, since its route fixes the parameters: the check of its file and the turn, then the
 * key; the parameters and the choice of the algorithm are folded under it. The key is read right before signing, so the
 * private key spends as little time in memory as possible; it is released after signing, when the user goes back, when
 * nobody uses it ({@link useKeyIdleLimit}), when the panel is hidden and when the page goes away. The key file and the
 * password go only to the Web Worker.
 *
 * For a document the key is not asked for before the browser checked the file and the server gave the turn. The browser
 * checks the SHA-256 of the file against the registered one, takes the turn to sign (waiting while another signer of a
 * parallel route holds it), adds the signature to the newest signed version in the cumulative formats (CAdES, PAdES,
 * ASiC-E; in XAdES and ASiC-S every signer signs the document itself) and renews the turn right before signing.
 * @param props The props.
 * @returns The wizard.
 */
export function SigningWizard({ target, active, onBusyChange, onSigned }: SigningWizardProps) {
    const { t } = useLingui();
    const [visiting] = useState(() => target.kind === "files" && target.visitor === true);
    const [client] = useState(() => new SigningClient(visiting ? visitorSources : undefined));
    const documentMode = target.kind === "document";
    // As the window was opened: once the seal is put, the card behind it asks for nothing more.
    const [sealing] = useState(() => target.kind === "document" && target.seal === true);
    const [round, setRound] = useState(0);
    const [files, setFiles] = useState<readonly DataFile[]>([]);
    /** Whether the signer is reading the document. */
    const [viewing, setViewing] = useState(false);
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
    // Whether the signed file was saved from the page.
    const [downloaded, setDownloaded] = useState(false);
    const queries = useQueryClient();
    const [documentSigned, setDocumentSigned] = useState(false);
    // The verification of what was just signed: the signers' details and the protocol of the result.
    const [report, setReport] = useState<ProtocolInput | null>(null);
    // The certificate it was signed with: the sheet of signatures marks the person's own one.
    const [ownSerial, setOwnSerial] = useState<string>();

    const names = files.map((file) => file.name);
    // A document is signed as its route asks: the author chose the format, the packaging and the level.
    const fixed: FixedParameters | null =
        documentMode && session
            ? {
                  format: session.profile.format,
                  packaging: session.profile.packaging,
                  level: asLevel(session.profile.format, session.profile.level),
                  international: Boolean(session.profile.international),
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
    // A document may be signed only once its file is checked and the turn is held (closing the window gives it up).
    const ready = !documentMode || (data.kind === "ready" && session !== null);
    const chosenLevel = fixed ? fixed.level : asLevel(chosenFormat, level);
    const summaryFormat = formatInfo?.title ?? chosenFormat;
    const packagingTitle = packagings.find((item) => item.id === chosenPackaging)?.title;
    // «Розміщення підпису» or «Формат підпису в контейнері»: detached or enveloped for CAdES and XAdES, the signature inside for ASiC; PAdES has none.
    const summaryType = formatInfo?.packaging
        ? packagingTitle
            ? t(packagingTitle)
            : chosenPackaging
        : isContainer(chosenFormat)
          ? signatureKind(chosenFormat, chosenLevel)
          : null;
    const summaryLevel = levelName(chosenFormat, chosenLevel);
    const algorithmTitle = algorithms.find((item) => item.id === algorithm)?.title;
    const international = fixed?.international === true;
    const summaryAlgorithm = international ? t`ECDSA або RSA` : algorithmTitle ? t(algorithmTitle) : algorithm;
    // A document for recipients in the EU is refused here, before anything is signed, when the key has only a national algorithm.
    const abroad = owner && international ? internationalCertificate(owner) : null;
    const keyUnsuitable = owner !== null && international && abroad === null;

    // A copy in the cabinet only when the user asks for it: the limits are read then, and nothing is uploaded that the
    // server would refuse for its format or size.
    const [keepCopy, setKeepCopy] = useState(false);
    // The statement binding the taxpayer number while it waits for the person's answer (review R2-W02).
    const [statement, setStatement] = useState<{ readonly text: string; readonly answer: (agreed: boolean) => void } | null>(null);
    // Copies are kept only for whoever holds the permission of the signing tool: the server refuses anybody else's (review R3-E04).
    const { user } = useAuthContext();
    const copiesKept = !documentMode && !visiting && user !== null && hasPermission(user, Permissions.signingUse);
    // Whether the taxpayer number is there and bound is told above the steps (TaxNumberStatus); a copy of files needs it.
    const profile = useQuery({ ...profileQuery, enabled: documentMode || copiesKept });
    // Without a taxpayer number the cabinet keeps no copy, so the choice is not offered at all.
    const offersCopy = copiesKept && Boolean(profile.data?.taxNumber);
    const limits = useQuery({ ...signedFileLimitsQuery(), enabled: offersCopy && keepCopy });
    const totalSize = files.reduce((sum, file) => sum + file.size, 0);
    const keepBlocked = copyRefusal();
    const keep = offersCopy && keepCopy && keepBlocked === null;

    /**
     * Adds files to the chosen ones: a file already in the list is left alone, another one under a taken name or over the
     * size the library signs is refused, and the rest are added.
     * @param selected The files the user chose or dropped.
     */
    function addFiles(selected: readonly File[]): void {
        const next = [...files];
        const large: string[] = [];
        let nameTaken = false;
        for (const file of selected) {
            const known = next.find((item) => item.name === file.name)?.file;
            if (known && known.size === file.size && known.lastModified === file.lastModified) {
                continue;
            }

            if (file.size > maxDataBytes) {
                large.push(file.name);
            } else if (known) {
                // A signature names its files, so two of one name could not be told apart.
                nameTaken = true;
            } else {
                next.push({ name: file.name, size: file.size, file });
            }
        }

        setFiles(next);
        if (large.length > 0) {
            const list = large.join(", ");
            toast(t`Файли понад 25 МБ не додано: ${list}`, { tone: "warning" });
        }

        if (nameTaken) {
            toast(t`Файл із такою назвою вже додано`, { tone: "warning" });
        }
    }

    /**
     * Takes a file off the list and moves the focus, whose button goes away, to the next one (without any, to the choice
     * of files).
     * @param name The name of the file.
     * @param button The pressed button.
     */
    function removeFile(name: string, button: HTMLElement): void {
        const row = button.closest("li");
        const neighbour = (row?.nextElementSibling ?? row?.previousElementSibling)?.querySelector("button");
        const choice = root.current?.querySelector<HTMLElement>("input[type=file]");
        setFiles(files.filter((file) => file.name !== name));
        (neighbour ?? choice)?.focus();
    }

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

    // Whether the key went away while the statement was waiting for an answer: nothing is signed then.
    const expired = useRef(false);
    useKeyIdleLimit(owner !== null && (!signing || statement !== null), () => {
        expired.current = true;
        statement?.answer(false);
        forget();
    });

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
     * @param current The attempt it belongs to: once another one began or the panel was hidden, it changes nothing.
     */
    async function prepareSession(current: number): Promise<void> {
        if (target.kind !== "document") {
            return;
        }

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

                // The code of the organization is entered in its structure: without it no seal can be checked.
                if (failure instanceof ApiError && failure.code === "organization_code_required") {
                    throw new DataStepError(
                        failure.detail ||
                            t`Адміністратор ще не вказав код ЄДРПОУ організації. Без нього накласти печатку не можна: зверніться до адміністратора.`,
                        true,
                    );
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
            // The panel was hidden while the server was giving the turn: nothing else would give it up.
            if (!shown.current) {
                giveUpTurn();
            }

            return;
        }

        ensureSameStep(fresh);
        let base: ArrayBuffer | null = null;
        if (fresh.baseSignatureId) {
            const buffer = await readFileBytes(
                apiUrl(`/api/v1/documents/${target.documentId}/signatures/${fresh.baseSignatureId}/file`),
            ).catch(() => {
                throw new DataStepError(t`Не вдалося завантажити останню підписану версію документа. Спробуйте ще раз.`, false);
            });
            if ((await sha256(buffer)) !== (fresh.baseSha256 ?? "").toLowerCase()) {
                throw new DataStepError(
                    t`Останню підписану версію змінено після підписання: її контрольна сума не збігається із зареєстрованою, тому підписати її не можна. Повідомте адміністратора.`,
                    true,
                );
            }

            base = buffer;
        }

        if (current === attempt.current) {
            previous.current = base;
            setSession(fresh);
            setData({ kind: "ready", signatures: fresh.baseSignatureId ? fresh.signatureCount : null });
        }
    }

    /**
     * Refuses to go on when the route now asks for the seal instead of a signature, or the other way round: the window
     * told the person something else, and another key is needed.
     * @param fresh The turn the server gave.
     */
    function ensureSameStep(fresh: SigningSessionDto): void {
        if (Boolean(fresh.seal) !== sealing) {
            throw new DataStepError(t`Маршрут документа змінився. Закрийте вікно й відкрийте документ ще раз.`, true);
        }
    }

    /**
     * Loads and checks the file of the document (once), then takes the turn to sign (every time the panel is shown).
     */
    async function openDocument(): Promise<void> {
        if (target.kind !== "document") {
            return;
        }

        const current = ++attempt.current;
        try {
            if (files.length === 0) {
                setData({ kind: "loading" });
                const buffer = await readFileBytes(apiUrl(`/api/v1/documents/${target.documentId}/file`)).catch(() => {
                    throw new DataStepError(t`Не вдалося завантажити файл документа. Спробуйте ще раз.`, false);
                });
                if (buffer.byteLength > maxDataBytes) {
                    throw new DataStepError(
                        t`Файл завеликий для підписання у браузері (понад 25 МБ). Попросіть автора замінити його меншим.`,
                        true,
                    );
                }

                if ((await sha256(buffer)) !== target.sha256.toLowerCase()) {
                    throw new DataStepError(
                        t`Контрольна сума файлу не збігається із зареєстрованою, тому підписати його не можна. Повідомте адміністратора.`,
                        true,
                    );
                }

                // The panel was hidden while the file was loading: no turn is taken for it.
                if (current !== attempt.current) {
                    return;
                }

                setFiles([{ name: target.fileName, size: buffer.byteLength, buffer }]);
            }

            await prepareSession(current);
        } catch (failure) {
            if (current === attempt.current) {
                showProblem(failure);
            }
        }
    }

    /**
     * Shows why the document cannot be signed now: a refused file in the window, a failed load as a toast with a button
     * to try again.
     * @param failure The failure of {@link openDocument} or {@link prepareSession}.
     */
    function showProblem(failure: unknown): void {
        if (failure instanceof DataStepError && failure.rejected) {
            setData({ kind: "error", message: failure.message });
            return;
        }

        setData({ kind: "failed" });
        const message =
            failure instanceof DataStepError
                ? failure.message
                : describeError(failure, t`Не вдалося розпочати підписання. Спробуйте ще раз.`);
        toast(message, { tone: "error" });
    }

    /**
     * Tells the server that the turn to sign is free.
     */
    function giveUpTurn(): void {
        if (target.kind !== "document") {
            return;
        }

        turnTaken.current = false;
        void api
            .DELETE("/api/v1/documents/{id}/signing-session", { params: { path: { id: target.documentId } }, keepalive: true })
            .catch(() => undefined);
    }

    /**
     * Gives up the turn to sign (the panel was hidden without signing).
     */
    function endSession(): void {
        attempt.current++;
        if (turnTaken.current || session) {
            setSession(null);
            giveUpTurn();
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
        if (!documentSigned) {
            void openDocument();
        }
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
        // A page the browser kept and shows again (its "back" button) gave the turn up when it was hidden.
        const restore = (event: PageTransitionEvent) => {
            if (event.persisted) {
                activate();
            }
        };
        window.addEventListener("pagehide", deactivate);
        window.addEventListener("pageshow", restore);
        return () => {
            clearTimeout(timer);
            window.removeEventListener("pagehide", deactivate);
            window.removeEventListener("pageshow", restore);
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
        expired.current = false;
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
        if (!owner || files.length === 0 || !ready || keyUnsuitable) {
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
                // The page was left while the server was renewing the turn: the key is released, nothing is signed.
                if (!shown.current) {
                    giveUpTurn();
                    return;
                }

                try {
                    ensureSameStep(fresh);
                } catch (failure) {
                    forget();
                    showProblem(failure);
                    return;
                }

                if (fresh.baseSignatureId !== (session?.baseSignatureId ?? null)) {
                    try {
                        await prepareSession(++attempt.current);
                    } catch (failure) {
                        // The version the other signer left cannot be signed: the window says why, and the key does not wait.
                        forget();
                        showProblem(failure);
                        return;
                    }

                    if (!shown.current) {
                        return;
                    }

                    throw new Error(
                        sealing
                            ? t`Тим часом документ підписав інший учасник. Завантажено останню версію — натисніть «Накласти печатку» ще раз.`
                            : t`Поки Ви підписували, документ підписав інший підписант. Завантажено останню версію — натисніть «Підписати» ще раз.`,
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
            // (review R2-W02); declining signs nothing. The seal is the organization's: nobody's number is bound by it.
            if ((target.kind === "document" && !sealing) || keep) {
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

            if (expired.current) {
                return;
            }

            await client.init();
            signed = await client.sign(chosenFormat, chosenPackaging, chosenLevel, algorithm, payload, base, international);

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
        setOwnSerial(abroad?.serial ?? owner.serial);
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

        setDownloaded(false);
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
                title={sealing ? t`Печатку накладено` : t`Документ підписано`}
                text={sealing ? t`Печатку збережено разом із документом.` : t`Підпис збережено.`}
                report={report && <SignatureReport input={report} ownSerial={ownSerial} />}
            />
        );
    }

    if (filesResult) {
        const onlyHere = filesResult.copy.kind !== "kept" && !downloaded;
        return (
            <SigningResult
                title={t`Файл підписано`}
                // Files are signed on a page of their own, right under its title.
                headingLevel={2}
                text={filesResult.summary}
                fileName={filesResult.fileName}
                report={report && <SignatureReport input={report} ownSerial={ownSerial} headingLevel={3} />}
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
                {onlyHere && <UnsavedFile />}
                <DownloadButton
                    bytes={filesResult.signed.signature}
                    fileName={filesResult.fileName}
                    label={t`Завантажити підписаний файл`}
                    onSaved={() => setDownloaded(true)}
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

    const viewable = target.kind === "document" && previewKind(target.fileName, target.isPdf) !== null;
    const fileUrl = target.kind === "document" ? apiUrl(`/api/v1/documents/${target.documentId}/file`) : "";
    const dataStep =
        target.kind === "document" ? (
            <div className={layout.stack}>
                <ul className={styles.files}>
                    <li className={styles.file}>
                        <span className={styles.fileIcon}>
                            <Icon icon={FileText} />
                        </span>
                        <span className={styles.fileName}>{target.fileName}</span>
                        {viewable ? (
                            <Button
                                className={styles.view}
                                variant="secondary"
                                icon={Eye}
                                disabled={!files[0]?.buffer}
                                onClick={() => setViewing(true)}
                            >
                                {t`Переглянути`}
                            </Button>
                        ) : (
                            <ButtonLink className={styles.view} href={fileUrl} download="" variant="secondary" icon={Download}>
                                {t`Завантажити`}
                            </ButtonLink>
                        )}
                    </li>
                </ul>
                {!viewable && <p className={styles.fact}>{t`Перегляд цього формату недоступний — завантажте файл`}</p>}
                <FilePreviewDialog
                    open={viewing}
                    onClose={() => setViewing(false)}
                    fileName={target.fileName}
                    isPdf={target.isPdf}
                    downloadUrl={fileUrl}
                    // The registered bytes, whose checksum was compared. The first signer signs these; a later one signs the
                    // newest signed version, which `previousVersion.ts` checked to hold the same document (review R6-C05).
                    load={() => Promise.resolve(files[0]?.buffer ?? new ArrayBuffer(0))}
                />
                <div className={layout.stackSm} aria-live="polite">
                    {data.kind === "loading" && (
                        <>
                            <p className={styles.fact}>{t`Перевіряємо, що файл не змінювався після реєстрації.`}</p>
                            <Progress />
                        </>
                    )}
                    {data.kind === "error" && <Alert tone="danger">{data.message}</Alert>}
                    {data.kind === "waiting" && (
                        <>
                            <Alert tone="outline" title={t`Зачекайте своєї черги`}>
                                {data.detail}
                            </Alert>
                            <Progress />
                        </>
                    )}
                    {data.kind === "failed" && (
                        <div className={layout.row}>
                            <Button variant="secondary" icon={RefreshCw} onClick={() => void openDocument()}>
                                {t`Спробувати ще раз`}
                            </Button>
                        </div>
                    )}
                    {data.kind === "ready" && (
                        <>
                            <p className={styles.fact}>
                                <Icon icon={BadgeCheck} size="sm" />
                                <span>{t`Цілісність підтверджено`}</span>
                            </p>
                            {data.signatures !== null && (
                                <p className={styles.fact}>
                                    <Icon icon={Signature} size="sm" />
                                    <span>
                                        {sealing
                                            ? t`Печатку буде додано до наявних підписів: ${data.signatures}`
                                            : t`Ваш підпис буде додано до наявних: ${data.signatures}`}
                                    </span>
                                </p>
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
                    compact={files.length > 0}
                    title={files.length > 0 ? t`Додати ще файли` : t`Перетягніть файли або натисніть, щоб обрати`}
                    hint={t`До 25 МБ кожен. Для XAdES та ASiC-E можна обрати кілька файлів; для PAdES — PDF.`}
                    onFiles={addFiles}
                />
                {files.length > 0 && (
                    <ul className={styles.files}>
                        {files.map(({ name, size }) => (
                            <li key={name} className={styles.file}>
                                <span className={styles.fileIcon}>
                                    <Icon icon={FileText} />
                                </span>
                                <span className={styles.fileName}>{name}</span>
                                <span className={styles.fileSize}>{formatFileSize(size)}</span>
                                <Button variant="ghost" icon={X} iconOnly onClick={(event) => removeFile(name, event.currentTarget)}>
                                    {t`Прибрати ${name}`}
                                </Button>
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
                summary={[formatInfo?.packaging ? summaryType : null, summaryLevel, summaryAlgorithm].filter(Boolean).join(" · ")}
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
                    hint={t`Після підписання підпис і файли буде надіслано на сервер: він перевірить підпис і збереже копію в розділі «Мої підписані файли». Якщо не позначати, файли не залишать Вашого пристрою.`}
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

    // The format, the type and the level, as both ways of signing list them.
    const signatureItems = [
        [t`Формат`, summaryFormat] as const,
        ...(summaryType === null
            ? []
            : [[isContainer(chosenFormat) ? t`Формат підпису в контейнері` : t`Розміщення підпису`, summaryType] as const]),
        [t`Рівень підпису`, summaryLevel] as const,
    ];

    const keyForm = (
        <div ref={keyArea} className={styles.key} tabIndex={-1}>
            {owner ? (
                <OwnerCard owner={owner} onForget={forget} busy={signing} />
            ) : (
                <KeyPanel key={keyRound} client={client} onRead={setOwner} />
            )}
        </div>
    );

    const keyStep = (
        <div className={layout.stack}>
            <div className={styles.summary}>
                <DescriptionList
                    items={[
                        [t`Файли`, names.join(", ")],
                        ...signatureItems,
                        [t`Алгоритм підпису`, summaryAlgorithm],
                        ...(copiesKept
                            ? [[t`Копія в кабінеті`, keep ? t`Зберегти після перевірки сервером` : t`Не зберігати`] as const]
                            : []),
                    ]}
                />
            </div>
            {keyForm}
        </div>
    );

    // Nothing asks for the key before the file is checked and the turn is held. The owner of a key already read stays on
    // the screen while a newer version of the document is loaded.
    const documentStep = (
        <div className={layout.stack}>
            {dataStep}
            {(ready || owner !== null) && keyForm}
            {keyUnsuitable && <InternationalKeyAlert />}
            {fixed && ready && (
                <Disclosure
                    icon={SlidersHorizontal}
                    title={t`Параметри підпису`}
                    hint={`${signatureName(fixed.format, fixed.level)} · ${summaryAlgorithm}`}
                >
                    <DescriptionList items={international ? [[t`Профіль`, t`для ЄС`], ...signatureItems] : signatureItems} />
                    <p className={[layout.textSm, layout.muted].join(" ")}>
                        {international &&
                            t`Параметри підпису задав автор маршруту. Документ призначено для отримувачів у ЄС, тому його підписують лише ключем ECDSA або RSA.`}
                        {!international &&
                            (isCumulative(fixed.format)
                                ? t`Параметри підпису задав автор маршруту: підписи всіх підписантів збираються в одному файлі. Алгоритм підпису оберіть самі.`
                                : t`Параметри підпису задав автор маршруту: кожен підписант підписує документ окремим файлом підпису. Алгоритм підпису оберіть самі.`)}
                    </p>
                    {!international && <AlgorithmField value={algorithm} onChange={setAlgorithm} />}
                </Disclosure>
            )}
        </div>
    );
    const documentLabel = sealing ? t`Накладання печатки` : t`Підписання документа`;
    const keyDescription = t`Ключ зчитується лише у Вашому браузері; пароль не передається на сервер.`;

    return (
        <div ref={root} className={layout.stackLg}>
            {sealing && <SealNote organization={session?.seal} owner={owner} />}
            {((documentMode && !sealing) || copiesKept) && <TaxNumberStatus target={target.kind} />}
            <Wizard
                key={round}
                label={documentMode ? documentLabel : t`Підписання файлів`}
                // A document is signed in a dialog, under its title; files on a page of their own, right under its title.
                headingLevel={documentMode ? 3 : 2}
                onBusyChange={onBusyChange}
                finish={
                    sealing ? { text: t`Накласти печатку`, icon: Award, run: sign } : { text: t`Підписати`, icon: Signature, run: sign }
                }
                steps={
                    documentMode
                        ? [
                              // The only step is never left: closing the window releases the key and gives up the turn.
                              {
                                  id: "key",
                                  title: sealing ? t`Ключ і печатка` : t`Ключ і підпис`,
                                  description: keyDescription,
                                  content: documentStep,
                                  complete: ready && files.length > 0 && owner !== null && !keyUnsuitable,
                              },
                          ]
                        : [
                              {
                                  id: "data",
                                  title: t`Файли`,
                                  description: copiesKept
                                      ? t`Файли не залишають Ваш пристрій, якщо Ви не збережете копію в кабінеті.`
                                      : t`Файли не залишають Ваш пристрій.`,
                                  content: dataStep,
                                  complete: files.length > 0,
                              },
                              {
                                  id: "parameters",
                                  title: t`Параметри`,
                                  description: copiesKept
                                      ? t`Формат, розміщення й рівень підпису, алгоритм, копія в кабінеті.`
                                      : t`Формат, розміщення й рівень підпису, алгоритм.`,
                                  content: parametersStep,
                                  complete: packagingIssue === null,
                              },
                              {
                                  id: "key",
                                  title: t`Ключ і підпис`,
                                  description: keyDescription,
                                  content: keyStep,
                                  complete: owner !== null,
                                  // The private key never outlives the step it is needed for.
                                  onLeave: () => forget(),
                              },
                          ]
                }
            />
            {statement && <TaxNumberStatement key={statement.text} text={statement.text} onAnswer={statement.answer} />}
        </div>
    );
}

/** The signed file on the page is always something to lose. */
const always = () => true;

/**
 * Asks before the person leaves the page while the only copy of the signed file is on it (review R6-E01).
 * @returns Nothing to see.
 */
function UnsavedFile() {
    const { t } = useLingui();
    useUnsavedChanges(always, t`Підписаний файл є лише на цій сторінці: завантажте його, інакше його буде втрачено.`);
    return null;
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
    /** Its level: 3 in a dialog, under the dialog's title. */
    readonly headingLevel?: 2 | 3;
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
export function SigningResult({ title, headingLevel = 3, text, fileName, note, children, report }: SigningResultProps) {
    const Heading = headingLevel === 2 ? "h2" : "h3";
    const root = useRef<HTMLDivElement>(null);
    const heading = useRef<HTMLHeadingElement>(null);

    // The result replaces the long last step, whose button stands at the bottom and had the focus: the heading takes it.
    useEffect(() => {
        if (document.activeElement === null || document.activeElement === document.body) {
            heading.current?.focus({ preventScroll: true });
        }

        revealTop(root.current);
    }, []);

    return (
        <div ref={root} className={styles.result}>
            <span className={styles.resultIcon}>
                <Icon icon={BadgeCheck} size="xl" />
            </span>
            {/* Only the outcome is announced: the sheet of signatures under it is searched and paged. */}
            <div className={styles.resultOutcome} role="status">
                <Heading ref={heading} className={styles.resultTitle} tabIndex={-1}>
                    {title}
                </Heading>
                <p className={styles.resultText}>{text}</p>
            </div>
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
    /** Called once the file was given to the browser. */
    readonly onSaved?: () => void;
}

/**
 * Offers bytes made in the browser as a file download; the object address is made on the click and let go soon after,
 * so a closed window holds no copy of the signature.
 * @param props The props.
 * @returns The button.
 */
export function DownloadButton({ bytes, fileName, label, onSaved }: DownloadButtonProps) {
    const { t } = useLingui();

    /**
     * Saves the file.
     */
    function save(): void {
        saveBlob(new Blob([bytes], { type: "application/octet-stream" }), fileName);
        onSaved?.();
    }

    return (
        <Button icon={Download} onClick={save}>
            {label ?? t`Завантажити ${fileName}`}
        </Button>
    );
}
