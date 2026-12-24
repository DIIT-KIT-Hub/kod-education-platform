import { useLingui } from "@lingui/react/macro";
import { Link } from "react-router";
import type { CounterpartyRefDto } from "@/shared/api/schema";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import styles from "./DocumentCounterparties.module.css";

/**
 * Props of {@link DocumentCounterparties}.
 */
export interface DocumentCounterpartiesProps {
    /** The counterparties of the document. */
    readonly counterparties: readonly CounterpartyRefDto[];
}

/**
 * The counterparties of a document; whoever may open the directory gets links to their cards.
 * @param props The props.
 * @returns The names, or nothing when the document has none.
 */
export function DocumentCounterparties({ counterparties }: DocumentCounterpartiesProps) {
    const { t } = useLingui();
    const user = useCurrentUser();
    const linked = hasPermission(user, Permissions.documentsCreate) || hasPermission(user, Permissions.counterpartiesManage);
    if (counterparties.length === 0) {
        return null;
    }

    return (
        <DescriptionList
            items={[
                [
                    t`Контрагенти`,
                    <ul key="counterparties" className={styles.names}>
                        {counterparties.map(({ id, name }) => (
                            <li key={id}>
                                {linked ? (
                                    <Link className={layout.link} to={`/counterparties/${id}`}>
                                        {name}
                                    </Link>
                                ) : (
                                    name
                                )}
                            </li>
                        ))}
                    </ul>,
                ],
            ]}
        />
    );
}
