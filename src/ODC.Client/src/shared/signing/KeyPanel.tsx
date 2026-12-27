import { useLingui } from "@lingui/react/macro";
import { CircleQuestionMark, Download, FileKey, FileBadge, KeyRound, RefreshCw } from "lucide-react";
import { useEffect, useRef, useState, type KeyboardEvent } from "react";
import { formatDate, formatDateTime } from "@/shared/i18n/format";
import { saveBlob } from "@/shared/lib/download";
import { revealTop } from "@/shared/lib/reveal";
import ink from "@/shared/styles/ink.module.css";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { Disclosure } from "@/shared/ui/Disclosure";
import { Field } from "@/shared/ui/Field";
import { FileDrop } from "@/shared/ui/FileDrop";
import { PasswordInput } from "@/shared/ui/PasswordInput";
import { Select } from "@/shared/ui/Select";
import { toast } from "@/shared/ui/Toast";
import { certificateFileName, orderCertificates, usageLabels } from "./certificates";
import type { KeyCertificate, KeyOwner, SigningClient } from "./client";
import { keyAccept } from "./formats";
import styles from "./Signing.module.css";

/**
 * Props of {@link KeyPanel}.
 */
export interface KeyPanelProps {
    /** The worker client. */
    readonly client: SigningClient;
    /** Called with the owner once the key is read. */
    readonly onRead: (owner: KeyOwner) => void;
}

/**
 * Reads a file key: the key file and its password, and in a folded panel the provider and the certificates, which the
 * cabinet usually finds by itself; the panel unfolds after a failed reading, whose message may ask for them. The key file
 * and the password go only to the Web Worker; the password field is cleared as soon as it is handed over. Remount the
 * panel (a new `key`) to clear it after the key is released: a key that finishes reading after the panel was replaced is
 * released, not reported.
 * Not a form: browsers neither submit it anywhere nor offer to save the key's password.
 * @param props The props.
 * @returns The panel.
 */
export function KeyPanel({ client, onRead }: KeyPanelProps) {
    const { t } = useLingui();
    const [providers, setProviders] = useState<readonly string[] | null>(null);
    const [provider, setProvider] = useState("-1");
    const [keyFile, setKeyFile] = useState<File | null>(null);
    const [certificates, setCertificates] = useState<readonly File[]>([]);
    const [password, setPassword] = useState("");
    const [busy, setBusy] = useState(false);
    // Whether the last reading failed: the provider and the certificates are shown then.
    const [failed, setFailed] = useState(false);
    const mounted = useRef(true);
    const root = useRef<HTMLDivElement>(null);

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
     * Leads to a field that is still empty: the button stands under the form, which may be longer than the window.
     * @param field The selector of the field.
     */
    function lead(field: string): void {
        root.current?.querySelector<HTMLElement>(field)?.focus({ preventScroll: true });
        revealTop(root.current);
    }

    /**
     * Hands the key and the password to the worker.
     */
    async function read(): Promise<void> {
        if (busy) {
            return;
        }

        if (!keyFile) {
            toast(t`Оберіть файл ключа.`, { tone: "warning" });
            lead("input[type=file]");
            return;
        }

        if (!password) {
            toast(t`Введіть пароль.`, { tone: "warning" });
            // Not by its type: a shown password is a text field.
            lead("input[autocomplete=new-password]");
            return;
        }

        setBusy(true);
        setFailed(false);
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
                setFailed(true);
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

    return (
        <div ref={root} className={layout.stack}>
            <FileDrop
                icon={FileKey}
                accept={keyAccept}
                title={keyFile?.name ?? t`Оберіть файл ключа`}
                hint="Key-6.dat, *.pfx, *.p12, *.pk8, *.jks, *.zs2"
                onFiles={(files) => setKeyFile(files[0] ?? null)}
            />
            <Field label={t`Пароль ключа`}>
                {(control) => (
                    <PasswordInput
                        {...control}
                        value={password}
                        onChange={(event) => setPassword(event.target.value)}
                        onKeyDown={readOnEnter}
                        autoComplete="new-password"
                        // A shown password is a text field: the keyboard of a phone would capitalize and correct it.
                        autoCapitalize="none"
                        autoCorrect="off"
                        spellCheck={false}
                        enterKeyHint="go"
                    />
                )}
            </Field>
            <Disclosure icon={FileBadge} title={t`Надавач і сертифікати`} hint={t`Якщо ключ не зчитується автоматично`} open={failed}>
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
                    icon={FileBadge}
                    accept=".cer,.crt,.der,.p7b"
                    multiple
                    title={certificates.length > 0 ? certificates.map((file) => file.name).join(", ") : t`Файли сертифікатів`}
                    hint="*.cer, *.crt, *.p7b"
                    onFiles={setCertificates}
                />
                <p className={[layout.textSm, layout.muted].join(" ")}>
                    {t`Підписування хмарними ключами («Дія.Підпис»), токенами й смарт-картками буде додано пізніше.`}
                </p>
            </Disclosure>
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
    /** Whether the key is signing right now: it cannot be changed for another one meanwhile. */
    readonly busy?: boolean;
    /** A heading instead of the owner's name (verification results). */
    readonly title?: string;
    /** Extra rows (e.g. the signing time). */
    readonly extra?: readonly (readonly [string, string | null])[];
}

/**
 * The owner of a key or a signature, from the certificate. A key read in the browser also lists every certificate of
 * the key as Дія does after reading it — what each is for («Цифровий підпис», «Неспростовність», «Протоколи розподілу ключів»
 * with the key type), `EU-<serial>.cer` to download — and what a certificate is.
 * @param props The props.
 * @returns The card.
 */
export function OwnerCard({ owner, onForget, busy, title, extra = [] }: OwnerCardProps) {
    const { t } = useLingui();
    const certificates = owner.certificates ?? [];
    return (
        <div className={styles.owner} data-inverse>
            <div className={layout.rowBetween}>
                <strong>{title ?? (owner.fullName || owner.commonName)}</strong>
                {onForget && (
                    <Button variant="ghost" size="sm" icon={RefreshCw} disabled={busy} onClick={onForget}>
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
                              [t`Чинний до`, owner.validTo ? formatDateTime(owner.validTo) : null] as const,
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
                                className={`${ink.ink} ${styles.certificate}`}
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
            <Disclosure icon={CircleQuestionMark} title={t`Що таке сертифікат?`}>
                <p className={styles.certificateHelp}>
                    {t`Сертифікат підтверджує, що відкритий ключ належить саме тій особі, чиї дані в ньому записано. Його видає кваліфікований надавач електронних довірчих послуг; він містить дані власника й надавача та строк чинності.`}
                </p>
                <p className={styles.certificateHelp}>
                    {t`Сертифікат «Неспростовність» засвідчує електронний підпис: саме ним підписують документи. Сертифікат протоколів розподілу ключів служить для шифрування. Файли *.cer відкриваються засобами операційної системи; особистий ключ у них не входить.`}
                </p>
            </Disclosure>
        </div>
    );
}
