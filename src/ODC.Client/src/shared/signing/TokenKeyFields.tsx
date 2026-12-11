import { useLingui } from "@lingui/react/macro";
import { KeyRound, RefreshCw, Usb } from "lucide-react";
import { useEffect, useRef, useState, type KeyboardEvent } from "react";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { Field } from "@/shared/ui/Field";
import { Icon } from "@/shared/ui/Icon";
import { PasswordInput } from "@/shared/ui/PasswordInput";
import { Select } from "@/shared/ui/Select";
import { toast } from "@/shared/ui/Toast";
import type { KeyOwner } from "./client";
import { tokenSoftware, TokenUnavailableError, type KeyDevice, type TokenMissing, type TokenSigningClient } from "./token";
import styles from "./Signing.module.css";

/**
 * Props of {@link TokenKeyFields}.
 */
export interface TokenKeyFieldsProps {
    /** The client of the IIT web library. */
    readonly token: TokenSigningClient;
    /** Called with the owner once the key is read. */
    readonly onRead: (owner: KeyOwner) => void;
}

/** Where the web library stands. */
type Connection =
    | { readonly state: "starting" }
    | { readonly state: "ready"; readonly devices: readonly KeyDevice[] }
    | { readonly state: "missing"; readonly missing: TokenMissing; readonly message: string }
    | { readonly state: "failed"; readonly message: string };

/**
 * Reads a key on a secure carrier through the IIT web library on the computer: the carrier and its PIN. The PIN goes
 * to the native library on the computer (never to the server) and the field is cleared as soon as it is handed over;
 * when the web library or its browser extension is missing, the panel says what to install. Remount it (a new `key`) to
 * clear it after the key is released.
 * @param props The props.
 * @returns The fields.
 */
export function TokenKeyFields({ token, onRead }: TokenKeyFieldsProps) {
    const { t } = useLingui();
    const [connection, setConnection] = useState<Connection>({ state: "starting" });
    const [attempt, setAttempt] = useState(0);
    const [device, setDevice] = useState("");
    const [pin, setPin] = useState("");
    const [busy, setBusy] = useState(false);
    const mounted = useRef(true);

    useEffect(() => {
        mounted.current = true;
        return () => {
            mounted.current = false;
        };
    }, []);

    // Connects to the web library and lists the carriers (again after "check again" or "refresh").
    useEffect(() => {
        let current = true;
        token
            .devices()
            .then((devices) => {
                if (current) {
                    setConnection({ state: "ready", devices });
                    setDevice((chosen) => (devices.some((d) => d.id === chosen) ? chosen : (devices[0]?.id ?? "")));
                }
            })
            .catch((failure: unknown) => {
                if (!current) {
                    return;
                }

                const message = failure instanceof Error ? failure.message : String(failure);
                setConnection(
                    failure instanceof TokenUnavailableError
                        ? { state: "missing", missing: failure.missing, message }
                        : { state: "failed", message },
                );
            });
        return () => {
            current = false;
        };
    }, [token, attempt]);

    /**
     * Asks the web library again (after installing what was missing, or plugging a carrier in).
     */
    function again(): void {
        setConnection({ state: "starting" });
        setAttempt((value) => value + 1);
    }

    /**
     * Hands the PIN to the web library and reads the key.
     */
    async function read(): Promise<void> {
        if (busy) {
            return;
        }

        if (!device) {
            toast(t`Оберіть носій ключа.`, { tone: "warning" });
            return;
        }

        if (!pin) {
            toast(t`Введіть PIN-код носія.`, { tone: "warning" });
            return;
        }

        setBusy(true);
        const secret = pin;
        setPin("");
        try {
            const owner = await token.readKey(device, secret);
            if (!mounted.current) {
                await token.resetKey();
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
     * Reads the key on Enter in the PIN field, as a form would.
     * @param event The key event.
     */
    function readOnEnter(event: KeyboardEvent<HTMLInputElement>): void {
        if (event.key === "Enter") {
            event.preventDefault();
            void read();
        }
    }

    if (connection.state === "missing" || connection.state === "failed") {
        const missing = connection.state === "missing" ? connection.missing : null;
        return (
            <div className={layout.stack}>
                <Alert tone="outline" title={t`Захищений носій недоступний`}>
                    <p>{connection.message}</p>
                    {missing && missing !== "browser" && (
                        <ul className={styles.links}>
                            <li>
                                <a
                                    href={missing === "update" ? tokenSoftware.windowsUpdate : tokenSoftware.windows}
                                    target="_blank"
                                    rel="noreferrer"
                                >
                                    {missing === "update" ? t`Оновлення веб-бібліотеки ІІТ для Windows` : t`Веб-бібліотека ІІТ для Windows`}
                                </a>
                            </li>
                            <li>
                                <a href={tokenSoftware.macos} target="_blank" rel="noreferrer">{t`Веб-бібліотека ІІТ для macOS`}</a>
                            </li>
                            <li>
                                <a href={tokenSoftware.linux} target="_blank" rel="noreferrer">{t`Веб-бібліотека ІІТ для Linux (deb)`}</a>
                            </li>
                            <li>
                                <a
                                    href={tokenSoftware.chrome}
                                    target="_blank"
                                    rel="noreferrer"
                                >{t`Розширення «ІІТ Користувач ЦСК» для Chrome, Edge та Opera`}</a>
                            </li>
                            <li>
                                <a
                                    href={tokenSoftware.firefox}
                                    target="_blank"
                                    rel="noreferrer"
                                >{t`Розширення «ІІТ Користувач ЦСК» для Firefox`}</a>
                            </li>
                        </ul>
                    )}
                    <p>
                        {missing === "extension"
                            ? t`Після встановлення розширення перезавантажте сторінку.`
                            : t`Докладно — у посібнику, розділ «Підписання захищеним носієм».`}
                    </p>
                </Alert>
                <Button variant="secondary" icon={RefreshCw} onClick={again}>
                    {t`Перевірити ще раз`}
                </Button>
            </div>
        );
    }

    const devices = connection.state === "ready" ? connection.devices : [];
    return (
        <div className={layout.stack}>
            <Field
                label={t`Носій ключа`}
                hint={
                    connection.state === "starting"
                        ? t`Під'єднання до веб-бібліотеки ІІТ на комп'ютері…`
                        : devices.length === 0
                          ? t`Носіїв не знайдено: під'єднайте носій і оновіть перелік.`
                          : undefined
                }
            >
                {(control) => (
                    <div className={styles.deviceRow}>
                        <Select
                            {...control}
                            value={device}
                            onChange={setDevice}
                            placeholder={t`Оберіть носій`}
                            options={devices.map((d) => ({ value: d.id, label: `${d.type} — ${d.device}` }))}
                        />
                        <Button variant="ghost" icon={RefreshCw} disabled={connection.state === "starting"} onClick={again}>
                            {t`Оновити перелік`}
                        </Button>
                    </div>
                )}
            </Field>
            <Field label={t`PIN-код носія`} hint={t`PIN-код передається лише веб-бібліотеці ІІТ на Вашому комп'ютері, не на сервер.`}>
                {(control) => (
                    <PasswordInput
                        {...control}
                        value={pin}
                        onChange={(event) => setPin(event.target.value)}
                        onKeyDown={readOnEnter}
                        autoComplete="off"
                        spellCheck={false}
                    />
                )}
            </Field>
            <Button icon={KeyRound} block busy={busy} disabled={connection.state !== "ready"} onClick={() => void read()}>
                {t`Зчитати ключ`}
            </Button>
            <p className={`${layout.muted} ${styles.note}`}>
                <Icon icon={Usb} size="sm" />
                <span>{t`Ключ лишається на носії: підпис створює веб-бібліотека ІІТ на Вашому комп'ютері.`}</span>
            </p>
        </div>
    );
}
