import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Link } from "react-router";
import { isGone } from "@/shared/api/loadErrors";
import { dealRoomStateNames } from "@/shared/i18n/display";
import { formatDate } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Card } from "@/shared/ui/Card";
import { PagedItems } from "@/shared/ui/PagedItems";
import { documentDealsQuery } from "@/features/documents/api/documentCardApi";
import styles from "./DocumentLinks.module.css";

/**
 * The deals a document is in: their members read it there.
 * @param props The document.
 * @returns The card; nothing for a document without deals, or for whoever may not know of them.
 */
export function DocumentDeals({ documentId }: { readonly documentId: string }) {
    const { t } = useLingui();
    const deals = useQuery(documentDealsQuery(documentId));
    if (!deals.data || deals.data.length === 0 || isGone(deals.error)) {
        return null;
    }

    return (
        <Card title={t`Угоди`} subtitle={t`Учасники цих угод можуть прочитати документ, коли його надіслано або показано чернетку.`}>
            <PagedItems items={deals.data}>
                {(shown) => (
                    <ul className={styles.links}>
                        {shown.map(({ roomId, name, state, addedAt, canOpen }) => (
                            <li key={roomId} className={styles.link}>
                                <span className={styles.text}>
                                    {canOpen ? (
                                        <Link className={layout.link} to={`/deals/${roomId}`}>
                                            {name}
                                        </Link>
                                    ) : (
                                        <span className={layout.strong}>{name}</span>
                                    )}
                                    <span className={[layout.textSm, layout.muted].join(" ")}>{t`Додано ${formatDate(addedAt)}`}</span>
                                </span>
                                <Badge tone={state === "Open" ? "success" : "outline"}>{t(dealRoomStateNames[state])}</Badge>
                            </li>
                        ))}
                    </ul>
                )}
            </PagedItems>
        </Card>
    );
}
