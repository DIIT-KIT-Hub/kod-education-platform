import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { RefreshCw } from "lucide-react";
import { Alert } from "@/shared/ui/Alert";
import { ButtonLink } from "@/shared/ui/Button";
import { contractQuery } from "./contractsApi";

/**
 * Props of {@link SupplementNotice}.
 */
export interface SupplementNoticeProps {
    /** The supplementary agreement. */
    readonly supplementId: string;
    /** The contract it changes. */
    readonly contractId: string;
}

/**
 * On the card of a completed supplementary agreement: leads whoever may carry its changes over to the contract. Nothing once
 * that is done, nor for anybody else.
 * @param props The props.
 * @returns The notice, or nothing.
 */
export function SupplementNotice({ supplementId, contractId }: SupplementNoticeProps) {
    const { t } = useLingui();
    const contract = useQuery(contractQuery(contractId));
    if (!contract.data?.supplements.some(({ id }) => id === supplementId)) {
        return null;
    }

    return (
        <Alert tone="outline" icon={RefreshCw} title={t`Чи змінює угода умови договору?`}>
            <p>{t`Перенесіть нову суму, строк або інші зміни до картки договору: кабінет не робить цього сам.`}</p>
            <ButtonLink size="sm" to={`/documents/${contractId}#contract`}>
                {t`Оновити умови договору`}
            </ButtonLink>
        </Alert>
    );
}
