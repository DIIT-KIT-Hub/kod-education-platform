import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { Ban, MailPlus } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { ExternalInvitationDto, ExternalParticipantDto } from "@/shared/api/schema";
import { invitationStateNames } from "@/shared/i18n/display";
import { formatDateTime } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Badge, type BadgeTone } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { confirm } from "@/shared/ui/ConfirmHost";
import { toast } from "@/shared/ui/Toast";
import { refreshDocuments } from "@/features/documents/api/documentsApi";
import { externalInvitationsApi } from "@/features/documents/api/externalInvitationsApi";
import styles from "./ExternalInvitation.module.css";

/** The looks of the states. */
const stateTones: Record<ExternalInvitationDto["state"], BadgeTone> = {
    Pending: "outline",
    Identified: "inverse",
    Signed: "success",
    Refused: "danger",
    Revoked: "dashed",
    Expired: "warning",
};

/**
 * Props of {@link ExternalInvitation}.
 */
export interface ExternalInvitationProps {
    /** The document. */
    readonly documentId: string;
    /** The invited person's name. */
    readonly name: string;
    /** How they are recognized and where the invitation stands. */
    readonly external: ExternalParticipantDto;
}

/**
 * What the card says of a participant without an account: that they are invited, the state of the invitation and, for the
 * author, the address with the buttons that send a new code or end the invitation.
 * @param props The props.
 * @returns The block.
 */
export function ExternalInvitation({ documentId, name, external }: ExternalInvitationProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [busy, setBusy] = useState<"resend" | "revoke" | null>(null);
    const { invitation, email, taxNumber, edrpou, isEuropean, europeanIdentifier } = external;
    const open = invitation?.state === "Pending" || invitation?.state === "Identified";
    const until = open ? formatDateTime(invitation.expiresAt) : null;
    const known = [
        email,
        taxNumber && t`РНОКПП ${taxNumber}`,
        edrpou && t`ЄДРПОУ ${edrpou}`,
        europeanIdentifier && t`ідентифікатор із сертифіката ${europeanIdentifier}`,
    ]
        .filter(Boolean)
        .join(" · ");

    /**
     * Runs an action and shows the document as it is after it, also when the server refused: it has changed then.
     * @param kind Which button is busy.
     * @param action The action.
     * @param done What to say after it.
     * @param failed What to say when the server gave no reason.
     */
    async function run(kind: "resend" | "revoke", action: () => Promise<unknown>, done: string, failed: string): Promise<void> {
        setBusy(kind);
        try {
            await action();
            toast(done);
        } catch (failure) {
            toast(describeError(failure, failed), { tone: "error" });
        }

        await refreshDocuments(queryClient);
        setBusy(null);
    }

    /**
     * Sends a new code.
     * @param id The invitation.
     */
    async function resend(id: string): Promise<void> {
        const agreed = await confirm({
            title: t`Надіслати запрошення ще раз?`,
            text: t`${name} отримає лист із новим кодом. Код із попереднього листа більше не діятиме.`,
            confirmText: t`Надіслати ще раз`,
        });
        if (agreed) {
            await run(
                "resend",
                () => externalInvitationsApi.resend(documentId, id),
                t`Запрошення надіслано`,
                t`Не вдалося надіслати запрошення. Спробуйте ще раз.`,
            );
        }
    }

    /**
     * Ends the invitation.
     * @param id The invitation.
     */
    async function revoke(id: string): Promise<void> {
        const agreed = await confirm({
            title: t`Відкликати запрошення?`,
            text: t`${name} більше не зможе відкрити й підписати документ. Маршрут чекатиме, доки Ви не надішлете запрошення ще раз або не відкличете документ.`,
            confirmText: t`Відкликати запрошення`,
            danger: true,
        });
        if (agreed) {
            await run(
                "revoke",
                () => externalInvitationsApi.revoke(documentId, id),
                t`Запрошення відкликано`,
                t`Не вдалося відкликати запрошення. Спробуйте ще раз.`,
            );
        }
    }

    return (
        <div className={styles.invitation}>
            <span className={[layout.textSm, layout.muted].join(" ")}>
                {isEuropean
                    ? t`Без облікового запису · підписує у власній програмі ключем, виданим у ЄС`
                    : t`Без облікового запису · підписує за запрошенням`}
            </span>
            {known && <span className={[layout.textSm, layout.muted].join(" ")}>{known}</span>}
            {invitation && (
                <span className={layout.cluster}>
                    <Badge tone={stateTones[invitation.state]}>{t(invitationStateNames[invitation.state])}</Badge>
                    {until && <span className={[layout.textSm, layout.muted].join(" ")}>{t`діє до ${until}`}</span>}
                </span>
            )}
            {invitation && (invitation.canResend || invitation.canRevoke) && (
                <span className={layout.cluster}>
                    {invitation.canResend && (
                        <Button
                            variant="secondary"
                            icon={MailPlus}
                            busy={busy === "resend"}
                            disabled={busy !== null}
                            onClick={() => void resend(invitation.id)}
                        >
                            {t`Надіслати ще раз`}
                        </Button>
                    )}
                    {invitation.canRevoke && (
                        <Button
                            variant="ghost"
                            icon={Ban}
                            busy={busy === "revoke"}
                            disabled={busy !== null}
                            onClick={() => void revoke(invitation.id)}
                        >
                            {t`Відкликати запрошення`}
                        </Button>
                    )}
                </span>
            )}
        </div>
    );
}
