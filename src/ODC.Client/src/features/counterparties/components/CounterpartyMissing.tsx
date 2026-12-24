import { useLingui } from "@lingui/react/macro";
import { ArrowLeft, Handshake } from "lucide-react";
import { isRefusal } from "@/shared/api/loadErrors";
import { ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { EmptyState } from "@/shared/ui/EmptyState";
import { PageHeader } from "@/shared/ui/PageHeader";

/**
 * Props of {@link CounterpartyMissing}.
 */
export interface CounterpartyMissingProps {
    /** Why the counterparty was not read. */
    readonly error: unknown;
}

/**
 * The page of a counterparty that cannot be shown: one that is gone is a state of the page, a failed load a toast.
 * @param props The props.
 * @returns The page.
 */
export function CounterpartyMissing({ error }: CounterpartyMissingProps) {
    const { t } = useLingui();
    return (
        <>
            <PageHeader title={t`Контрагент`} breadcrumbs={[{ text: t`Контрагенти`, to: "/counterparties" }, { text: t`Контрагент` }]} />
            {isRefusal(error) && (
                <Card>
                    <EmptyState icon={Handshake} title={t`Контрагента не знайдено`} text={t`Можливо, його вже видалено.`}>
                        <ButtonLink to="/counterparties" icon={ArrowLeft}>
                            {t`До контрагентів`}
                        </ButtonLink>
                    </EmptyState>
                </Card>
            )}
        </>
    );
}
