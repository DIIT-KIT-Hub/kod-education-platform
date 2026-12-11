import { useLingui } from "@lingui/react/macro";
import { Download, FileKey, FileBadge, KeyRound, RefreshCw } from "lucide-react";
import { useEffect, useRef, useState, type KeyboardEvent } from "react";
import { formatDate, formatDateTime } from "@/shared/i18n/format";
import { saveBlob } from "@/shared/lib/download";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { Field } from "@/shared/ui/Field";
import { FileDrop } from "@/shared/ui/FileDrop";
import { PasswordInput } from "@/shared/ui/PasswordInput";
import { Segmented } from "@/shared/ui/Segmented";
import { Select } from "@/shared/ui/Select";
import { toast } from "@/shared/ui/Toast";
import { certificateFileName, orderCertificates, usageLabels } from "./certificates";
import type { KeyCertificate, KeyOwner, SigningClient } from "./client";
import { keyAccept } from "./formats";
import styles from "./Signing.module.css";
import type { TokenSigningClient } from "./token";
import { TokenKeyFields } from "./TokenKeyFields";

/** The kinds of key the panel reads: a key file, or a key on a secure carrier through the IIT web library. */
export type KeyKind = "file" | "token";

/**
 * Props of {@link KeyPanel}.
 */
export interface KeyPanelProps {
    /** The worker client. */
    readonly client: SigningClient;
    /** The client of the IIT web library for keys on secure carriers (without it only a file key is offered). */
    readonly token?: TokenSigningClient;
    /** The kind of key chosen (kept by the wizard, so it survives a new round of the panel). */
    readonly kind?: KeyKind;
    /** Called when another kind is chosen. */
    readonly onKindChange?: (kind: KeyKind) => void;
    /** Called with the owner once the key is read. */
    readonly onRead: (owner: KeyOwner) => void;
}

/**
 * Reads a key: a file key (provider, key file, password and optional certificates) or, with a {@link TokenSigningClient},
 * a key on a secure carrier ({@link TokenKeyFields}). The key file and the password go only to
 * the Web Worker; the password field is cleared as soon as it is handed over. Remount the panel (a new `key`) to clear
 * it after the key is released: a key that finishes reading after the panel was replaced is released, not reported.
 * Not a form: browsers neither submit it anywhere nor offer to save the key's password.
 * @param props The props.
 * @returns The panel.
 */
export function KeyPanel({ client, token, kind = "file", onKindChange, onRead }: KeyPanelProps) {
    const { t } = useLingui();
    const [providers, setProviders] = useState<readonly string[] | null>(null);
    const [provider, setProvider] = useState("-1");
    const [keyFile, setKeyFile] = useState<File | null>(null);
    const [certificates, setCertificates] = useState<readonly File[]>([]);
    const [password, setPassword] = useState("");
    const [busy, setBusy] = useState(false);
    const mounted = useRef(true);

    // A key read after the panel left (another key, the wizard hidden) belongs to nobody.
    useEffect(() => {
        mounted.current = true;
        return () => {
            mounted.current = false;
        };
    }, []);

    // The provider list arrives with the library.
    useEffect(() => {
        let current = true;
        client.init().then(
            (info) => current && setProviders(info.providers),
            () => current && setProviders([]),
        );
        return () => {
            current = false;
        };
    }, [client]);

    /**
     * Hands the key and the password to the worker.
     */
    async function read(): Promise<void> {
        if (busy) {
            return;
        }

        if (!keyFile) {
            toast(t`Оберіть файл ключа.`, { tone: "warning" });
            return;
        }

        if (!password) {
            toast(t`Введіть пароль.`, { tone: "warning" });
            return;
        }

        setBusy(true);
        const secret = password;
        setPassword("");
        try {
            await client.init();
            const keyBuffer = await keyFile.arrayBuffer();
            const certificateBuffers = await Promise.all(certificates.map((file) => file.arrayBuffer()));
            const owner = await client.readKey(keyFile.name, keyBuffer, secret, Number(provider), certificateBuffers);
            if (!mounted.current) {
                await client.resetKey();
                return;
            }

            onRead(owner);
        } catch (failure) {
            if (mounted.current) {
                toast(failure instanceof Error ? failure.message : String(failure), { tone: "error" });
            }
        } finally {
            if (mounted.current) {
                setBusy(false);
            }
        }
    }

    /**
     * Reads the key on Enter in the password field, as a form would.
     * @param event The key event.
     */
    function readOnEnter(event: KeyboardEvent<HTMLInputElement>): void {
        if (event.key === "Enter") {
            event.preventDefault();
            void read();
        }
    }

    const kinds = (
        <Segmented
            label={t`Тип ключа`}
            value={token ? kind : "file"}
            onChange={(value) => {
                if (value === "file" || value === "token") {
                    onKindChange?.(value);
                }
            }}
            options={[
                { value: "file", label: t`Файловий ключ`, hint: "Key-6.dat, PFX, JKS…" },
                { value: "token", label: t`Захищений носій`, hint: t`токен чи смарт-картка`, disabled: !token },
                { value: "cloud", label: t`Хмарний / Дія.Підпис`, hint: t`у розробці`, disabled: true },
            ]}
        />
    );

    if (token && kind === "token") {
        return (
            <div className={layout.stack}>
                {kinds}
                <TokenKeyFields token={token} onRead={onRead} />
            </div>
        );
    }

    return (
        <div className={layout.stack}>
            {kinds}
            <Field label={t`Надавач електронних довірчих послуг`}>
                {(control) => (
                    <Select
                        {...control}
                        value={provider}
                        onChange={setProvider}
                        options={[
                            { value: "-1", label: t`Визначити автоматично` },
                            ...(providers ?? []).map((name, index) => ({ value: String(index), label: name })),
                        ]}
                    />
                )}
            </Field>
            <FileDrop
                icon={FileKey}
                accept={keyAccept}
                title={keyFile?.name ?? t`Оберіть файл ключа`}
                hint="Key-6.dat, *.pfx, *.p12, *.pk8, *.jks, *.zs2"
                onFiles={(files) => setKeyFile(files[0] ?? null)}
            />
            <Field label={t`Пароль захисту ключа`} hint={t`Пароль не передається на сервер.`}>
                {(control) => (
                    <PasswordInput
                        {...control}
                        value={password}
                        onChange={(event) => setPassword(event.target.value)}
                        onKeyDown={readOnEnter}
                        autoComplete="new-password"
                        spellCheck={false}
                    />
                )}
            </Field>
            <details className={styles.details}>
                <summary>{t`Додати сертифікати вручну (якщо надавач не підтримує автоматичне завантаження)`}</summary>
                <FileDrop
                    icon={FileBadge}
                    accept=".cer,.crt,.der,.p7b"
                    multiple
                    title={certificates.length > 0 ? certificates.map((file) => file.name).join(", ") : t`Файли сертифікатів`}
                    hint="*.cer, *.crt, *.p7b"
                    onFiles={setCertificates}
                />
            </details>
            <Button icon={KeyRound} block busy={busy} onClick={() => void read()}>
                {t`Зчитати ключ`}
            </Button>
        </div>
    );
}

/**
 * Props of {@link OwnerCard}.
 */
export interface OwnerCardProps {
    /** The key owner. */
    readonly owner: KeyOwner;
    /** Releases the key so another one can be read. */
    readonly onForget?: () => void;
    /** A heading instead of the owner's name (verification results). */
    readonly title?: string;
    /** Extra rows (e.g. the signing time). */
    readonly extra?: readonly (readonly [string, string | null])[];
}

/**
 * The owner of a key or a signature, from the certificate. A key read in the browser also lists every certificate of
 * the key as Дія does after reading it — what each is for («ЕЦП», «Неспростовність», «Протоколи розподілу ключів»
 * with the key type), `EU-<serial>.cer` to download — and what a certificate is.
 * @param props The props.
 * @returns The card.
 */
export function OwnerCard({ owner, onForget, title, extra = [] }: OwnerCardProps) {
    const { t } = useLingui();
    const certificates = owner.certificates ?? [];
    return (
        <div className={styles.owner} data-inverse>
            <div className={layout.rowBetween}>
                <strong>{title ?? (owner.fullName || owner.commonName)}</strong>
                {onForget && (
                    <Button variant="ghost" size="sm" icon={RefreshCw} onClick={onForget}>
                        {t`Інший ключ`}
                    </Button>
                )}
            </div>
            <DescriptionList
                inverse
                items={[
                    [t`Організація`, owner.organization],
                    [t`Посада`, owner.title],
                    [t`РНОКПП`, owner.drfo],
                    [t`ЄДРПОУ`, owner.edrpou],
                    [t`Надавач`, owner.issuer],
                    // The list below names every certificate with its own number and term.
                    ...(certificates.length > 0
                        ? []
                        : [
                              [t`Сертифікат №`, owner.serial] as const,
                              [t`Дійсний до`, owner.validTo ? formatDateTime(owner.validTo) : null] as const,
                          ]),
                    ...extra,
                ]}
            />
            {certificates.length > 0 && <KeyCertificates certificates={certificates} />}
        </div>
    );
}

/**
 * Props of {@link KeyCertificates}.
 */
interface KeyCertificatesProps {
    /** The certificates of the key. */
    readonly certificates: readonly KeyCertificate[];
}

/**
 * «Сертифікати» of a key read in the browser: one row per certificate with what its key is for and its file, which
 * downloads as `EU-<serial>.cer` (the DER the library holds; the certificate is public, nothing of the key goes with
 * it), then «Що таке сертифікат?».
 * @param props The props.
 * @returns The list.
 */
function KeyCertificates({ certificates }: KeyCertificatesProps) {
    const { t } = useLingui();
    return (
        <div className={styles.certificates}>
            <span className={styles.certificatesTitle}>{t`Сертифікати`}</span>
            <ul className={styles.certificateList}>
                {orderCertificates(certificates).map((certificate) => {
                    const fileName = certificateFileName(certificate);
                    const usage = usageLabels(certificate.usage, certificate.keyType).join(", ") || t`Сертифікат`;
                    const term =
                        certificate.validFrom && certificate.validTo
                            ? t`чинний з ${formatDate(certificate.validFrom)} до ${formatDate(certificate.validTo)}`
                            : null;
                    return (
                        <li key={`${certificate.serial}-${certificate.usage}`}>
                            <button
                                type="button"
                                className={styles.certificate}
                                aria-label={t`Завантажити сертифікат ${fileName}: ${usage}`}
                                onClick={() => saveBlob(new Blob([certificate.data], { type: "application/pkix-cert" }), fileName)}
                            >
                                <FileBadge aria-hidden className={styles.certificateIcon} />
                                <span className={styles.certificateText}>
                                    <span className={styles.certificateUsage}>{usage}</span>
                                    <span className={styles.certificateFile}>
                                        {fileName}
                                        {term && <> · {term}</>}
                                    </span>
                                </span>
                                <Download aria-hidden className={styles.certificateIcon} />
                            </button>
                        </li>
                    );
                })}
            </ul>
            <details className={styles.details}>
                <summary>{t`Що таке сертифікат?`}</summary>
                <p className={styles.certificateHelp}>
                    {t`Сертифікат підтверджує, що відкритий ключ належить саме тій особі, чиї дані в ньому записано. Його видає кваліфікований надавач електронних довірчих послуг; він містить дані власника й надавача та строк чинності.`}
                </p>
                <p className={styles.certificateHelp}>
                    {t`Сертифікат «Неспростовність» засвідчує кваліфікований електронний підпис: саме ним підписують документи. Сертифікат протоколів розподілу ключів служить для шифрування. Файли *.cer відкриваються засобами операційної системи; особистий ключ у них не входить.`}
                </p>
            </details>
        </div>
    );
}
