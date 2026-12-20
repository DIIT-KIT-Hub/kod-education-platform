import { useLingui } from "@lingui/react/macro";
import { BadgeCheck, FileSignature, TriangleAlert } from "lucide-react";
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
 * Verifies a signed file in the browser: who signed, the certificate, the time and the integrity of the data, with
 * every signer's details as Дія shows them and the protocol of the verification to download. Nothing is uploaded.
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
    const answer = useRef<HTMLDivElement>(null);

    // The answer grows above the button that asked for it, longer than the window with several signers.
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
     * Verifies the chosen files.
     */
    async function verify(): Promise<void> {
        setBusy(true);
        setError(null);
        setResult(null);
        setProtocol(null);
        try {
            await client.init();
            const payload = await Promise.all(files.map(async (file) => ({ name: file.name, data: await file.arrayBuffer() })));
            const verified = await client.verify(payload);
            setResult(verified);
            setProtocol(protocolOf(verified, files, verifiedAt()));
        } catch (failure) {
            // Leaving the page during a verification is no failure.
            if (!(failure instanceof SigningCancelledError)) {
                toast(failure instanceof Error ? failure.message : String(failure), { tone: "error" });
            }
        } finally {
            setBusy(false);
        }
    }

    const format = result?.format ?? "";
    const container = result?.container ?? "";
    const count = result?.signatures.length ?? 0;

    return (
        <div className={layout.stack}>
            <FileDrop
                icon={FileSignature}
                multiple
                title={
                    files.length > 0 ? files.map((file) => file.name).join(", ") : t`Перетягніть підписаний файл (і за потреби оригінал)`
                }
                hint={t`*.p7s, *.pdf, *.xml, *.asics, *.asice. Для зовнішнього підпису додайте також підписаний файл.`}
                onFiles={(selected) => {
                    setFiles(selected);
                    setResult(null);
                    setProtocol(null);
                    setError(null);
                }}
            />
            <div ref={answer} className={layout.stack} aria-live="polite">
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
                                <span>{t`${format} · ${container} · підписів: ${count}`}</span>
                                <br />
                                <span>
                                    {t`Бібліотека підтвердила підписи, але браузер не зміг прочитати будову файлу (він зашифрований, пошкоджений або надто складний), тож не може сказати, чи не додано щось після останнього підпису. Не вважайте підписи дійсними за цією перевіркою: для документа кабінету остаточний висновок — перевірка підпису на сервері, яку показує картка документа.`}
                                </span>
                            </Alert>
                        ) : (
                            <Alert tone="inverse" icon={BadgeCheck} title={t`Підписи дійсні`}>
                                {t`${format} · ${container} · підписів: ${count}`}
                            </Alert>
                        )}
                        {result.changedAfterSigning && (
                            <Alert tone="danger" title={t`Файл змінено після останнього підпису`}>
                                {t`Підписи стосуються попередньої версії PDF: те, що додано в кінець файлу пізніше, ніхто не підписував.`}
                            </Alert>
                        )}
                        {protocol && <SignatureReport input={protocol} />}
                        {result.content && <DownloadButton bytes={result.content.data} fileName={result.content.name} />}
                    </>
                )}
            </div>
            <div className={styles.submit}>
                <Button icon={BadgeCheck} busy={busy} disabled={files.length === 0} onClick={() => void verify()}>
                    {t`Перевірити`}
                </Button>
            </div>
        </div>
    );
}
