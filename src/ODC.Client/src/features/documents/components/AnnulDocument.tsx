import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { FileX2 } from "lucide-react";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { useNavigate } from "react-router";
import { z } from "zod";
import { ApiError, describeError } from "@/shared/api/problem";
import type { DocumentDetailsDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { PersonName } from "@/shared/ui/PersonName";
import { Textarea } from "@/shared/ui/Textarea";
import { toast } from "@/shared/ui/Toast";
import { annulmentApi } from "@/features/documents/api/annulmentApi";
import { refreshDocuments } from "@/features/documents/api/documentsApi";
import styles from "./annulment.module.css";
import { PagedItems } from "@/shared/ui/PagedItems";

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
            {document.annulmentParties.length > 0 ? (
                <AnnulDialog document={document} open={open} onClose={() => setOpen(false)} />
            ) : (
                <NoPartiesDialog open={open} onClose={() => setOpen(false)} />
            )}
        </>
    );
}

/**
 * Says why a document nobody signed as a party cannot be annulled by agreement.
 * @param props The state of the dialog.
 * @returns The dialog.
 */
function NoPartiesDialog({ open, onClose }: { readonly open: boolean; readonly onClose: () => void }) {
    const { t } = useLingui();
    return (
        <Dialog
            open={open}
            onClose={onClose}
            title={t`Документ не можна анулювати за згодою сторін`}
            actions={<Button onClick={onClose}>{t`Зрозуміло`}</Button>}
        >
            <p>
                {t`Згоду дають ті, хто підписав документ, а якщо його лише погоджували — ті, хто погодив. У цьому документі таких сторін немає: печатка організації стороною не вважається.`}
            </p>
        </Dialog>
    );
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
    const parties = document.annulmentParties;
    const approved = parties.every((party) => party.role === "Approve");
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
                    <PagedItems items={parties}>
                        {(shown) => (
                            <ul className={styles.parties}>
                                {shown.map((party) => (
                                    <li key={party.id}>
                                        <PersonName name={party.fullName} photoId={party.photoId} meta={party.position} />
                                    </li>
                                ))}
                            </ul>
                        )}
                    </PagedItems>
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
