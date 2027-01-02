import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Ban, Download, FileCheck2, FileUp } from "lucide-react";
import { useState } from "react";
import { Link } from "react-router";
import { isGone } from "@/shared/api/loadErrors";
import { apiUrl } from "@/shared/api/organization";
import { describeError } from "@/shared/api/problem";
import type { DealRoomDto, DealRoomOfferDto } from "@/shared/api/schema";
import { dealOfferStateNames } from "@/shared/i18n/display";
import { formatDateTime, formatDay, formatFileSize } from "@/shared/i18n/format";
import { downloadFile } from "@/shared/lib/download";
import { finallyDo } from "@/shared/lib/finallyDo";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { PagedItems } from "@/shared/ui/PagedItems";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { dealOffersQuery } from "@/features/deals/api/dealsApi";
import { offerStateTones } from "@/features/deals/lib/deals";
import { AcceptOfferDialog } from "./AcceptOfferDialog";
import { DeclineOfferDialog } from "./DeclineOfferDialog";
import { OfferDialog } from "./OfferDialog";
import styles from "./deals.module.css";

/** A file somebody decides on, and how. */
interface Decision {
    /** The file. */
    readonly offer: DealRoomOfferDto;
    /** Whether it is accepted. */
    readonly accepts: boolean;
}

/**
 * The files offered in a deal: every one for whoever leads it, their own for the others. Nothing is shown when there is
 * neither a file nor the right to offer one.
 * @param props The deal.
 * @returns The card.
 */
export function DealOffers({ deal }: { readonly deal: DealRoomDto }) {
    const { t } = useLingui();
    const offers = useQuery(dealOffersQuery(deal.id));
    const [offering, setOffering] = useState(false);
    const [decision, setDecision] = useState<Decision | null>(null);
    const [loading, setLoading] = useState<string | null>(null);

    if (offers.isPending) {
        return (
            <Card title={t`Запропоновані файли`}>
                <SkeletonList rows={2} />
            </Card>
        );
    }

    if (!offers.data || isGone(offers.error) || (offers.data.items.length === 0 && !offers.data.canOffer)) {
        return null;
    }

    const { items, canOffer } = offers.data;

    /**
     * Downloads a file.
     * @param offer The file.
     */
    async function download({ id, fileName }: DealRoomOfferDto): Promise<void> {
        setLoading(id);
        await finallyDo(
            () =>
                downloadFile(apiUrl(`/api/v1/deal-rooms/${deal.id}/offers/${id}/file`), fileName).catch((failure: unknown) =>
                    toast(describeError(failure, t`Не вдалося завантажити файл. Спробуйте ще раз.`), { tone: "error" }),
                ),
            () => setLoading(null),
        );
    }

    return (
        <Card
            title={t`Запропоновані файли`}
            subtitle={
                deal.canLead
                    ? t`Файли від учасників. Прийнятий стане документом, а без рішення файл видаляється за 30 днів.`
                    : t`Ваші файли для цієї угоди. Чи стануть вони документами, вирішує ведучий.`
            }
            actions={
                canOffer && (
                    <Button variant="secondary" icon={FileUp} onClick={() => setOffering(true)}>
                        {t`Запропонувати файл`}
                    </Button>
                )
            }
        >
            {items.length === 0 ? (
                <p className={layout.muted}>{t`Файлів ще не пропонували.`}</p>
            ) : (
                <PagedItems items={items}>
                    {(shown) => (
                        <ul className={styles.sheets}>
                            {shown.map((offer) => (
                                <li key={offer.id} className={styles.sheet}>
                                    <OfferText offer={offer} />
                                    <span className={layout.cluster}>
                                        <Badge tone={offerStateTones[offer.state]}>{t(dealOfferStateNames[offer.state])}</Badge>
                                        {offer.canDownload && (
                                            <Button
                                                variant="ghost"
                                                iconOnly
                                                icon={Download}
                                                busy={loading === offer.id}
                                                onClick={() => void download(offer)}
                                            >
                                                {t`Завантажити файл: ${offer.fileName}`}
                                            </Button>
                                        )}
                                        {offer.canAccept && (
                                            <Button
                                                variant="secondary"
                                                icon={FileCheck2}
                                                onClick={() => setDecision({ offer, accepts: true })}
                                            >
                                                {t`Прийняти`}
                                            </Button>
                                        )}
                                        {offer.canDecline && (
                                            <Button variant="dangerQuiet" icon={Ban} onClick={() => setDecision({ offer, accepts: false })}>
                                                {t`Відхилити`}
                                            </Button>
                                        )}
                                    </span>
                                </li>
                            ))}
                        </ul>
                    )}
                </PagedItems>
            )}
            {offering && <OfferDialog roomId={deal.id} onClose={() => setOffering(false)} />}
            {decision?.accepts && <AcceptOfferDialog roomId={deal.id} offer={decision.offer} onClose={() => setDecision(null)} />}
            {decision && !decision.accepts && (
                <DeclineOfferDialog roomId={deal.id} offer={decision.offer} onClose={() => setDecision(null)} />
            )}
        </Card>
    );
}

/**
 * What is known of an offered file: whose it is, until when it waits, or what was decided.
 * @param props The file.
 * @returns The lines.
 */
function OfferText({ offer }: { readonly offer: DealRoomOfferDto }) {
    const { t } = useLingui();
    const small = [layout.textSm, layout.muted].join(" ");
    const decider = offer.decidedBy?.fullName;
    return (
        <span className={styles.sheetText}>
            <span className={layout.strong}>{offer.fileName}</span>
            <span className={small}>
                {[formatFileSize(offer.size), offer.submittedBy.fullName, formatDateTime(offer.submittedAt)].join(" · ")}
            </span>
            {offer.expiresAt && <span className={small}>{t`Чекає на рішення до ${formatDay(offer.expiresAt)}`}</span>}
            {offer.decidedAt && decider && <span className={small}>{t`Рішення: ${decider}, ${formatDateTime(offer.decidedAt)}`}</span>}
            {offer.reason && <span className={[layout.textSm, styles.text].join(" ")}>{t`Причина: ${offer.reason}`}</span>}
            {offer.documentId && (
                <Link className={[layout.link, layout.textSm].join(" ")} to={`/documents/${offer.documentId}`}>
                    {t`Відкрити документ`}
                </Link>
            )}
        </span>
    );
}
