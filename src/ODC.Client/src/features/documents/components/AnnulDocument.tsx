import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { FileX2 } from "lucide-react";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { useNavigate } from "react-router";
import { z } from "zod";
import { ApiError, describeError } from "@/shared/api/problem";
import type { DocumentDetailsDto, DocumentParticipantDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { PersonName } from "@/shared/ui/PersonName";
import { Textarea } from "@/shared/ui/Textarea";
import { toast } from "@/shared/ui/Toast";
import { annulmentApi } from "@/features/documents/api/annulmentApi";
import { refreshDocuments } from "@/features/documents/api/documentsApi";
import { isApprovedOnly } from "@/features/documents/lib/annulment";
import styles from "./annulment.module.css";

/** The longest reason (matches Document.AnnulmentGroundsMaxLength). */
const maxReasonLength = 2000;

/**
 * Props of {@link AnnulDocument}.
 */
export interface AnnulDocumentProps {
    /** The completed document. */
    readonly document: DocumentDetailsDto;
    /** Whether another change of the document is under way. */
    readonly disabled: boolean;
}

/**
 * The button that begins the annulment of a document by agreement of its parties, with its dialog.
 * @param props The props.
 * @returns The button.
 */
export function AnnulDocument({ document, disabled }: AnnulDocumentProps) {
    const { t } = useLingui();
    const [open, setOpen] = useState(false);
    return (
        <>
            <Button variant="dangerQuiet" icon={FileX2} disabled={disabled} onClick={() => setOpen(true)}>
                {t`Анулювати за згодою сторін`}
            </Button>
            <AnnulDialog document={document} open={open} onClose={() => setOpen(false)} />
        </>
    );
}

/**
 * Whose agreement the annulment needs: everybody who signed the document, or approved one that nobody signed. Whoever put
 * the seal of the organization on it is no party (matches Document.FindParties).
 * @param document The document.
 * @returns The people in the order of the route.
 */
function partiesOf(document: DocumentDetailsDto): readonly DocumentParticipantDto[] {
    const [role, decided] = isApprovedOnly(document) ? (["Approve", "Approved"] as const) : (["Sign", "Signed"] as const);
    return document.stages
        .flatMap((stage) => stage.participants)
        .filter((participant) => participant.role === role && participant.status === decided);
}

/**
 * Tells what the annulment is, names the parties and asks for the reason.
 * @param props The document and the state of the dialog.
 * @returns The dialog.
 */
function AnnulDialog({
    document,
    open,
    onClose,
}: {
    readonly document: DocumentDetailsDto;
    readonly open: boolean;
    readonly onClose: () => void;
}) {
    const { t } = useLingui();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const approved = isApprovedOnly(document);
    const schema = z.object({
        reason: z
            .string()
            .trim()
            .min(1, t`Вкажіть причину: її побачать сторони.`)
            .max(maxReasonLength, t`Причина не може бути довшою за ${maxReasonLength} символів.`),
    });
    const { register, handleSubmit, formState } = useForm({ resolver: zodResolver(schema), defaultValues: { reason: "" } });

    /**
     * Sends the act to the parties and opens its card. When the document has changed meanwhile, the card shows it as it is now.
     * @param form The form values.
     */
    async function start(form: z.infer<typeof schema>): Promise<void> {
        let act: { readonly id: string };
        try {
            act = await annulmentApi.start(document.id, form.reason);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося розпочати анулювання. Спробуйте ще раз.`), { tone: "error" });
            if (failure instanceof ApiError && failure.status === 409) {
                onClose();
                await refreshDocuments(queryClient);
            }

            return;
        }

        onClose();
        toast(t`Акт про анулювання надіслано сторонам`);
        void refreshDocuments(queryClient);
        await navigate(`/documents/${act.id}`);
    }

    return (
        <Dialog
            open={open}
            onClose={onClose}
            locked={formState.isSubmitting}
            title={t`Анулювати документ за згодою сторін?`}
            description={
                approved
                    ? t`Кабінет складе акт про анулювання й надішле його сторонам. Документ залишиться чинним, доки акт не погодять усі.`
                    : t`Кабінет складе акт про анулювання й надішле його сторонам. Документ залишиться чинним, доки акт не підпишуть усі.`
            }
        >
            <form className={layout.stack} noValidate onSubmit={(event) => void handleSubmit(start)(event)}>
                <div className={layout.stackSm}>
                    <p className={layout.strong}>{approved ? t`Акт мають погодити:` : t`Акт мають підписати:`}</p>
                    <ul className={styles.parties}>
                        {partiesOf(document).map((party) => (
                            <li key={party.userId}>
                                <PersonName name={party.fullName} photoId={party.photoId} meta={party.position} />
                            </li>
                        ))}
                    </ul>
                </div>
                {document.annexCount > 0 && <p>{t`Разом із документом буде анульовано всі його додатки.`}</p>}
                <Field
                    label={t`Причина анулювання`}
                    required
                    error={formState.errors.reason?.message}
                    hint={t`Її буде записано в акті, який побачать усі сторони.`}
                >
                    {(ids) => <Textarea {...ids} {...register("reason")} maxLength={maxReasonLength} />}
                </Field>
                <DialogActions>
                    <Button variant="secondary" disabled={formState.isSubmitting} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" variant="danger" icon={FileX2} busy={formState.isSubmitting}>
                        {t`Надіслати акт сторонам`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
