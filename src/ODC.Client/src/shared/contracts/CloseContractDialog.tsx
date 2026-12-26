import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { CircleCheck, CircleX } from "lucide-react";
import { useState } from "react";
import { ApiError, describeError } from "@/shared/api/problem";
import type { ContractClosure } from "@/shared/api/schema";
import { kyivDay } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { DatePicker } from "@/shared/ui/DatePicker";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Textarea } from "@/shared/ui/Textarea";
import { toast } from "@/shared/ui/Toast";
import { contractsApi, refreshContracts } from "./contractsApi";
import { contractLimits } from "./contractTerms";
import { UnsettledConfirmation } from "./UnsettledConfirmation";

/**
 * Props of {@link CloseContractDialog}.
 */
export interface CloseContractDialogProps {
    /** The document. */
    readonly documentId: string;
    /** How the contract ends. */
    readonly closure: ContractClosure;
    /** Whether the parties still disagree on it, as far as the person sees: closing it then asks to confirm that. */
    readonly unsettled: boolean;
    /** When the shown card was changed. */
    readonly shownChangedAt: string;
    /** The first day the contract may end on, or null. */
    readonly from: string | null;
    /** Closes the window. */
    readonly onClose: () => void;
}

/**
 * Closes a contract: terminated before its end, or carried out. It cannot be undone, and the window says so.
 * @param props The props.
 * @returns The window.
 */
export function CloseContractDialog({ documentId, closure, unsettled, shownChangedAt, from, onClose }: CloseContractDialogProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const terminates = closure === "Terminated";
    const today = kyivDay(new Date());
    const [day, setDay] = useState(today);
    const [text, setText] = useState("");
    const [agreed, setAgreed] = useState(false);
    const [checked, setChecked] = useState(false);
    const [saving, setSaving] = useState(false);
    const missingDay = !day;
    const missingReason = terminates && !text.trim();
    const missingAgreement = unsettled && !agreed;

    /**
     * Closes the contract. When the card has changed meanwhile, the page shows it as it is now.
     */
    async function save(): Promise<void> {
        setChecked(true);
        if (saving || missingDay || missingReason || missingAgreement) {
            return;
        }

        setSaving(true);
        try {
            await (terminates
                ? contractsApi.terminate(documentId, { day, reason: text.trim(), shownChangedAt })
                : contractsApi.complete(documentId, { day, note: text.trim() || null, shownChangedAt }));
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося позначити договір. Спробуйте ще раз.`), { tone: "error" });
            setSaving(false);
            if (failure instanceof ApiError && failure.status === 409) {
                onClose();
                await refreshContracts(queryClient);
            }

            return;
        }

        onClose();
        toast(terminates ? t`Договір позначено розірваним` : t`Договір позначено виконаним`);
        await refreshContracts(queryClient);
    }

    return (
        <Dialog
            open
            locked={saving}
            onClose={onClose}
            title={terminates ? t`Позначити договір розірваним?` : t`Позначити договір виконаним?`}
            description={t`Умови більше не можна буде змінити, а нагадування припиняться. Скасувати це не можна.`}
        >
            <form
                className={layout.stack}
                noValidate
                onSubmit={(event) => {
                    event.preventDefault();
                    void save();
                }}
            >
                <Field
                    label={terminates ? t`Дата розірвання` : t`Дата виконання`}
                    required
                    error={checked && missingDay ? t`Оберіть день, не пізніший за сьогодні.` : undefined}
                >
                    {(ids) => <DatePicker {...ids} value={day} min={from ?? undefined} max={today} onChange={setDay} />}
                </Field>
                <Field
                    label={terminates ? t`Причина` : t`Примітка (необов'язково)`}
                    required={terminates}
                    error={checked && missingReason ? t`Вкажіть причину розірвання.` : undefined}
                >
                    {(ids) => (
                        <Textarea
                            {...ids}
                            maxLength={contractLimits.reason}
                            value={text}
                            onChange={(event) => setText(event.target.value)}
                        />
                    )}
                </Field>
                {unsettled && <UnsettledConfirmation agreed={agreed} missing={checked && missingAgreement} onAgree={setAgreed} />}
                <DialogActions>
                    <Button variant="secondary" disabled={saving} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button
                        type="submit"
                        variant={terminates ? "danger" : "primary"}
                        icon={terminates ? CircleX : CircleCheck}
                        busy={saving}
                    >
                        {terminates ? t`Позначити розірваним` : t`Позначити виконаним`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
