import { useLingui } from "@lingui/react/macro";
import type { DealRoomDto } from "@/shared/api/schema";
import { formatDateTime } from "@/shared/i18n/format";
import { Card } from "@/shared/ui/Card";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import styles from "./deals.module.css";

/**
 * What is known of a deal. A guest is told of no counterparties.
 * @param props The deal.
 * @returns The card.
 */
export function DealFacts({ deal }: { readonly deal: DealRoomDto }) {
    const { t } = useLingui();
    return (
        <Card title={t`Про угоду`}>
            <DescriptionList
                items={[
                    [t`Опис`, deal.description && <span className={styles.text}>{deal.description}</span>],
                    [t`Контрагенти`, deal.counterparties.map(({ name }) => name).join(", ")],
                    [t`Веде підрозділ`, deal.unitName],
                    [t`Створено`, `${formatDateTime(deal.createdAt)}, ${deal.createdBy.fullName}`],
                    [t`Закрито`, deal.closedAt && formatDateTime(deal.closedAt)],
                    [t`Ви в угоді з`, deal.joinedAt && formatDateTime(deal.joinedAt)],
                ]}
            />
        </Card>
    );
}
