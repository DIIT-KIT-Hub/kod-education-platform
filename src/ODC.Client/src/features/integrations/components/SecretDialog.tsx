import { useLingui } from "@lingui/react/macro";
import { Check } from "lucide-react";
import type { ReactNode } from "react";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { CopyButton } from "@/shared/ui/CopyButton";
import { Dialog } from "@/shared/ui/Dialog";
import styles from "./integrations.module.css";

/**
 * Props of {@link SecretDialog}.
 */
export interface SecretDialogProps {
    /** The secret, or null while there is none to show. */
    readonly secret: string | null;
    /** The title. */
    readonly title: string;
    /** What the secret is for. */
    readonly text: string;
    /** Called once the person says they have kept it. */
    readonly onClose: () => void;
    /** What else needs the secret while it is shown. */
    readonly children?: ReactNode;
}

/**
 * Shows a new secret the only time it can be seen. Escape and the backdrop do not close it: a slip would lose the secret.
 * @param props The props.
 * @returns The dialog.
 */
export function SecretDialog({ secret, title, text, onClose, children }: SecretDialogProps) {
    const { t } = useLingui();
    return (
        <Dialog
            open={secret !== null}
            onClose={onClose}
            locked
            title={title}
            description={text}
            actions={
                secret !== null && (
                    <>
                        <CopyButton value={secret}>{t`Скопіювати`}</CopyButton>
                        <Button icon={Check} onClick={onClose}>
                            {t`Закрити, усе збережено`}
                        </Button>
                    </>
                )
            }
        >
            {secret !== null && (
                <div className={layout.stack}>
                    <code className={styles.secret}>{secret}</code>
                    <Alert tone="outline" title={t`Більше Ви його не побачите`}>
                        {t`Збережіть його в менеджері паролів або в налаштуваннях програми. Не надсилайте його поштою чи в чаті.`}
                    </Alert>
                    {children}
                </div>
            )}
        </Dialog>
    );
}
