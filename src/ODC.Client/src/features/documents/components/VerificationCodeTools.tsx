import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { QrCode, ShieldOff } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { DocumentVerificationCodeDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { CopyButton } from "@/shared/ui/CopyButton";
import { toast } from "@/shared/ui/Toast";
import { documentVerificationApi, documentVerificationKeys } from "@/features/documents/api/documentVerificationApi";

/**
 * Props of {@link VerificationCodeTools}.
 */
export interface VerificationCodeToolsProps {
    /** The document. */
    readonly documentId: string;
    /** Its public code and what the person may do with it. */
    readonly code: DocumentVerificationCodeDto;
}

/**
 * The public code of a document above its sheet: create it, copy its address, revoke it. Shown on the screen only.
 * @param props The props.
 * @returns The card, or nothing for a person who can neither create the code nor has one to read.
 */
export function VerificationCodeTools({ documentId, code }: VerificationCodeToolsProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [busy, setBusy] = useState(false);

    /**
     * Changes the code and reads it again.
     * @param work The change.
     * @param done The notification.
     * @param failed The message of a failure without one of its own.
     */
    async function run(work: () => Promise<unknown>, done: string, failed: string): Promise<void> {
        setBusy(true);
        try {
            await work();
            toast(done);
        } catch (failure) {
            toast(describeError(failure, failed), { tone: "error" });
        } finally {
            // After a refusal too: somebody else may have created or revoked the code meanwhile.
            // The annexes get and lose their codes with the document: the protocol names their addresses.
            await Promise.all([
                queryClient.invalidateQueries({ queryKey: documentVerificationKeys.code(documentId) }),
                queryClient.invalidateQueries({ queryKey: documentVerificationKeys.protocol(documentId) }),
            ]);
            setBusy(false);
        }
    }

    /**
     * Revokes the code after a confirmation.
     */
    async function revoke(): Promise<void> {
        const agreed = await confirm({
            title: t`Відкликати код перевірки?`,
            text: t`QR-код на вже надрукованих аркушах перестане працювати назавжди. Для нових аркушів можна створити інший код.`,
            confirmText: t`Відкликати код`,
            danger: true,
        });
        if (agreed) {
            await run(
                () => documentVerificationApi.revokeCode(documentId),
                t`Код перевірки відкликано`,
                t`Не вдалося відкликати код. Спробуйте ще раз.`,
            );
        }
    }

    const revokeButton = code.canRevoke && (
        <Button variant="dangerQuiet" icon={ShieldOff} busy={busy} onClick={() => void revoke()}>
            {t`Відкликати код`}
        </Button>
    );

    if (code.address) {
        return (
            <Card
                title={t`Код перевірки`}
                subtitle={t`QR-код на аркуші відкриває сторінку, де будь-хто без входу в кабінет побачить номер документа, його статус і підписи.`}
            >
                <div className={layout.cluster}>
                    <CopyButton value={code.address}>{t`Скопіювати адресу`}</CopyButton>
                    {revokeButton}
                </div>
            </Card>
        );
    }

    if (code.isUnreadable) {
        return (
            <Card
                title={t`Код перевірки не вдалося прочитати`}
                subtitle={
                    code.canRevoke
                        ? t`Відкличте його та створіть новий, щоб на аркуші був QR-код.`
                        : t`Автор документа може відкликати його та створити новий.`
                }
            >
                {revokeButton && <div className={layout.cluster}>{revokeButton}</div>}
            </Card>
        );
    }

    if (!code.canCreate) {
        return null;
    }

    return (
        <Card
            title={t`Додайте QR-код для перевірки`}
            subtitle={t`Будь-хто з паперовою копією зможе без входу в кабінет побачити номер документа, його статус, імена підписантів і дані їхніх сертифікатів. Назву й вміст документа сторінка не показує.`}
        >
            <div className={layout.cluster}>
                <Button
                    icon={QrCode}
                    busy={busy}
                    onClick={() =>
                        void run(
                            () => documentVerificationApi.createCode(documentId),
                            t`Код перевірки створено`,
                            t`Не вдалося створити код. Спробуйте ще раз.`,
                        )
                    }
                >
                    {t`Створити код перевірки`}
                </Button>
            </div>
        </Card>
    );
}
