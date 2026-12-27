import { useLingui } from "@lingui/react/macro";
import { BadgeCheck, FilePlus2, FileSignature, RefreshCw, TriangleAlert } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { revealTop } from "@/shared/lib/reveal";
import { SigningCancelledError, SigningClient, type VerifyResult } from "@/shared/signing/client";
import { SignatureReport } from "@/shared/signing/SignatureReport";
import type { ProtocolInput } from "@/shared/signing/signatureRows";
import { DownloadButton } from "@/shared/signing/SigningWizard";
import layout from "@/shared/styles/layout.module.css";
import styles from "./VerifyPanel.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { FileDrop } from "@/shared/ui/FileDrop";
import { Progress } from "@/shared/ui/Progress";
import { toast } from "@/shared/ui/Toast";

/**
 * The moment of a verification (read in a handler, never during render).
 * @returns Now.
 */
function verifiedAt(): Date {
    return new Date();
}

/**
 * What the protocol of a verification names: the signature file, and the signed files — those beside a detached
 * signature, the content of an enveloped one, else the signed file itself (a PDF, a container).
 * @param result The verification.
 * @param files The files the user chose.
 * @param at When it was verified.
 * @returns The protocol's input.
 */
function protocolOf(result: VerifyResult, files: readonly File[], at: Date): ProtocolInput {
    const signature = files.find((item) => item.name === result.container) ?? files[0];
    const signatureFile = { name: signature?.name ?? result.container, size: signature?.size ?? 0 };
    const beside = files.filter((item) => item !== signature).map((item) => ({ name: item.name, size: item.size }));
    const dataFiles =
        beside.length > 0
            ? beside
            : result.content
              ? [{ name: result.content.name, size: result.content.data.byteLength }]
              : [signatureFile];
    return { result, signatureFile, dataFiles, createdAt: at };
}

/**
 * Verifies a signed file in the browser as soon as it is chosen: who signed, the certificate, the time and the integrity
 * of the data, with every signer's details as Дія shows them and the protocol of the verification to download. A
 * signature kept apart from its file does not pass alone, so the signed file may be added to it. Nothing is uploaded.
 * @returns The panel.
 */
export function VerifyPanel() {
    const { t } = useLingui();
    const [client] = useState(() => new SigningClient());
    const [files, setFiles] = useState<readonly File[]>([]);
    const [result, setResult] = useState<VerifyResult | null>(null);
    const [protocol, setProtocol] = useState<ProtocolInput | null>(null);
    const [error, setError] = useState<string | null>(null);
    const [busy, setBusy] = useState(false);
    // Whether the last verification of the chosen files failed (the reason is a toast).
    const [failed, setFailed] = useState(false);
    // Whether the chosen files were verified once, with any answer: they may be verified again then.
    const [verified, setVerified] = useState(false);
    // The number of the last verification: files chosen while one runs start another, whose answer alone is shown.
    const run = useRef(0);
    const answer = useRef<HTMLDivElement>(null);

    // The answer may be longer than the window with several signers: its start is brought into view.
    useEffect(() => {
        if (result) {
            revealTop(answer.current);
        }
    }, [result]);

    // The library loads in the background while the user picks the files; leaving the page ends the worker.
    useEffect(() => {
        client.init().catch((failure: unknown) => setError(failure instanceof Error ? failure.message : String(failure)));
        return () => client.dispose();
    }, [client]);

    /**
     * Verifies files and shows what was found.
     * @param chosen The files: the signed one, or a signature with the file it signs.
     */
    async function verify(chosen: readonly File[]): Promise<void> {
        // The window of the system was closed without a choice.
        if (chosen.length === 0) {
            return;
        }

        const current = ++run.current;
        if (chosen !== files) {
            setFiles(chosen);
            setVerified(false);
        }

        setBusy(true);
        setFailed(false);
        setError(null);
        setResult(null);
        setProtocol(null);
        try {
            await client.init();
            const payload = await Promise.all(chosen.map(async (file) => ({ name: file.name, data: await file.arrayBuffer() })));
            const found = await client.verify(payload);
            if (current === run.current) {
                setResult(found);
                setProtocol(protocolOf(found, chosen, verifiedAt()));
            }
        } catch (failure) {
            // Leaving the page during a verification is no failure.
            if (current === run.current && !(failure instanceof SigningCancelledError)) {
                setFailed(true);
                toast(failure instanceof Error ? failure.message : String(failure), { tone: "error" });
            }
        } finally {
            if (current === run.current) {
                setBusy(false);
                setVerified(true);
            }
        }
    }

    const format = result?.format ?? "";
    const container = result?.container ?? "";
    const count = result?.signatures.length ?? 0;
    const summary = t`${format} · ${container} · підписів: ${count}`;
    // A lone CAdES or XAdES signature that did not pass is most often kept apart from the file it signs.
    const alone = failed && files.length === 1 && files.every((file) => /\.(p7s|xml)$/i.test(file.name));

    return (
        <div className={layout.stack}>
            <FileDrop
                icon={FileSignature}
                multiple
                title={
                    files.length > 0 ? files.map((file) => file.name).join(", ") : t`Перетягніть підписаний файл (і за потреби оригінал)`
                }
                hint={t`*.p7s, *.pdf, *.xml, *.asics, *.asice. Для зовнішнього підпису додайте також підписаний файл.`}
                onFiles={(selected) => void verify(selected)}
            />
            {busy && <Progress />}
            <div ref={answer} className={layout.stack}>
                {/* Only the outcome is announced: the sheet of signatures under it is searched and paged. */}
                <div className={layout.stack} aria-live="polite">
                    {error && (
                        <Alert tone="danger" title={t`Перевірку не пройдено`}>
                            {error}
                        </Alert>
                    )}
                    {result && (
                        <>
                            {result.structureUnchecked ? (
                                // The library checked the signatures, but the browser could not read the PDF through its
                                // cross-reference: nothing tells whether it was changed after the newest signature.
                                <Alert tone="danger" icon={TriangleAlert} title={t`Будову PDF не вдалося перевірити`}>
                                    <span>{summary}</span>
                                    <br />
                                    <span>
                                        {t`Бібліотека підтвердила підписи, але браузер не зміг прочитати будову файлу: він зашифрований, пошкоджений або надто складний. Тому невідомо, чи не додано щось після останнього підпису, і вважати підписи дійсними за цією перевіркою не можна. Якщо це документ кабінету, відкрийте його картку: там є результат перевірки на сервері.`}
                                    </span>
                                </Alert>
                            ) : result.changedAfterSigning ? (
                                // The signatures hold for an earlier version only, so the file as it is now is never called valid.
                                <>
                                    <Alert tone="danger" title={t`Файл змінено після останнього підпису`}>
                                        {t`Підписи стосуються попередньої версії PDF: те, що додано в кінець файлу пізніше, ніхто не підписував.`}
                                    </Alert>
                                    <p className={layout.muted}>{summary}</p>
                                </>
                            ) : (
                                <Alert tone="inverse" icon={BadgeCheck} title={t`Підписи дійсні`}>
                                    {summary}
                                </Alert>
                            )}
                        </>
                    )}
                </div>
                {protocol && <SignatureReport input={protocol} headingLevel={2} />}
                {result?.content && (
                    <div className={styles.content}>
                        <DownloadButton bytes={result.content.data} fileName={result.content.name} />
                    </div>
                )}
            </div>
            {alone && (
                <FileDrop
                    icon={FilePlus2}
                    compact
                    multiple
                    title={t`Додати підписаний файл`}
                    hint={t`Потрібен, якщо підпис зберігається окремо від файлу.`}
                    onFiles={(added) => {
                        if (added.length > 0) {
                            void verify([...files, ...added]);
                        }
                    }}
                />
            )}
            {verified && (
                <div className={styles.again}>
                    <Button variant="secondary" icon={RefreshCw} busy={busy} onClick={() => void verify(files)}>
                        {t`Перевірити ще раз`}
                    </Button>
                </div>
            )}
        </div>
    );
}
