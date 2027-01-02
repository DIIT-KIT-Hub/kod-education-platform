import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { dealPlacesQuery } from "@/shared/api/dealRooms";
import { isElsewhere } from "@/shared/api/organization";
import { dealRoomStateNames } from "@/shared/i18n/display";
import { formatAgo } from "@/shared/i18n/format";
import { useOrganization } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Card } from "@/shared/ui/Card";
import { OrganizationLink } from "@/shared/ui/OrganizationLink";
import { PagedItems } from "@/shared/ui/PagedItems";
import { dealStateTones } from "@/features/deals/lib/deals";
import styles from "./deals.module.css";

/**
 * The deals the person is in at other organizations: the register holds those of one organization only.
 * @returns The card; nothing without such deals.
 */
export function DealsElsewhere() {
    const { t } = useLingui();
    const organization = useOrganization();
    const places = useQuery(dealPlacesQuery);
    const others = (places.data ?? []).filter((place) => isElsewhere(place.organizationCode, organization?.code));
    if (others.length === 0) {
        return null;
    }

    return (
        <Card title={t`Угоди в інших організаціях`} subtitle={t`Угоди, до яких Вас додали інші організації.`}>
            <PagedItems items={others}>
                {(shown) => (
                    <ul className={styles.sheets}>
                        {shown.map((place) => (
                            <li key={place.id} className={styles.sheet}>
                                <span className={styles.sheetText}>
                                    <OrganizationLink
                                        className={layout.link}
                                        organizationCode={place.organizationCode}
                                        to={`/deals/${place.id}`}
                                    >
                                        {place.name}
                                    </OrganizationLink>
                                    <span className={[layout.textSm, layout.muted].join(" ")}>
                                        {[place.organizationName, formatAgo(place.activeAt)].join(" · ")}
                                    </span>
                                </span>
                                <Badge tone={dealStateTones[place.state]}>{t(dealRoomStateNames[place.state])}</Badge>
                            </li>
                        ))}
                    </ul>
                )}
            </PagedItems>
        </Card>
    );
}
