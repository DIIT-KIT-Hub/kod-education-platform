import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { Save } from "lucide-react";
import { useRef, useState } from "react";
import { flushSync } from "react-dom";
import { ApiError, describeError } from "@/shared/api/problem";
import type { ContractDto, ContractSupplementDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { toast } from "@/shared/ui/Toast";
import { contractsApi, refreshContracts } from "./contractsApi";
import { ContractTermsFields } from "./ContractTermsFields";
import { contractFormOf, contractProblems, contractRequest } from "./contractTerms";

/**
 * Props of {@link ContractTermsDialog}.
 */
export interface ContractTermsDialogProps {
    /** The document. */
    readonly documentId: string;
    /** Its card as it is shown. */
    readonly contract: ContractDto;
    /** The supplementary agreement the terms are carried over from, or null. */
    readonly basis: ContractSupplementDto | null;
    /** Closes the window. */
    readonly onClose: () => void;
}

/**
 * Changes the terms of a contract. It is mounted for one change, so every opening begins with the saved terms.
 * @param props The props.
 * @returns The window.
 */
export function ContractTermsDialog({ documentId, contract, basis, onClose }: ContractTermsDialogProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const element = useRef<HTMLFormElement>(null);
    const [form, setForm] = useState(() => contractFormOf(contract.terms));
    const [checked, setChecked] = useState(false);
    const [saving, setSaving] = useState(false);
    const number = basis?.registrationNumber ?? "";

    /**
     * Saves the terms. When the card has changed meanwhile, the window closes and the page shows it as it is now.
     */
    async function save(): Promise<void> {
        if (saving) {
            return;
        }

        if (Object.keys(contractProblems(form)).length > 0) {
            // The marks must be on the page before the focus looks for them.
            flushSync(() => setChecked(true));
            element.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
            return;
        }

        setSaving(true);
        try {
            await contractsApi.setTerms(documentId, contractRequest(form, contract.changedAt, basis?.id ?? null));
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося зберегти умови договору. Спробуйте ще раз.`), { tone: "error" });
            setSaving(false);
            if (failure instanceof ApiError && failure.status === 409) {
                onClose();
                await refreshContracts(queryClient);
            }

            return;
        }

        onClose();
        toast(t`Умови договору збережено`);
        await refreshContracts(queryClient);
    }

    return (
        <Dialog
            open
            wide
            locked={saving}
            onClose={onClose}
            title={contract.terms ? t`Оновити умови договору` : t`Умови договору`}
            description={
                basis
                    ? t`Перенесіть зміни з додаткової угоди № ${number}. У картці договору буде видно, що змінилося й на підставі чого.`
                    : t`Це відомості для реєстру й нагадувань. Файл документа не зміниться.`
            }
        >
            <form
                ref={element}
                className={layout.stack}
                noValidate
                onSubmit={(event) => {
                    event.preventDefault();
                    void save();
                }}
            >
                <ContractTermsFields form={form} checked={checked} limited={!contract.canEdit} onChange={setForm} />
                <DialogActions>
                    <Button variant="secondary" disabled={saving} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" icon={Save} busy={saving}>
                        {t`Зберегти умови`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
