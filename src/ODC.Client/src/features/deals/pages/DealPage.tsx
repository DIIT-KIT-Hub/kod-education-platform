import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { FileText, History, MessagesSquare, Users } from "lucide-react";
import type { ReactNode } from "react";
import { useParams } from "react-router";
import { isRefusal } from "@/shared/api/loadErrors";
import type { DealRoomDto } from "@/shared/api/schema";
import { dealRoomRoleNames, dealRoomStateNames } from "@/shared/i18n/display";
import { useViewParams } from "@/shared/lib/viewParams";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Badge } from "@/shared/ui/Badge";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { Tab, Tabs } from "@/shared/ui/Tabs";
import { dealDocumentsQuery, dealMembersQuery, dealOffersQuery, dealQuery } from "@/features/deals/api/dealsApi";
import { DealActions } from "@/features/deals/components/DealActions";
import { DealDocuments } from "@/features/deals/components/DealDocuments";
import { DealFacts } from "@/features/deals/components/DealFacts";
import { DealMembers } from "@/features/deals/components/DealMembers";
import { DealMissing } from "@/features/deals/components/DealMissing";
import { DealOffers } from "@/features/deals/components/DealOffers";
import { DealTimeline } from "@/features/deals/components/DealTimeline";
import styles from "@/features/deals/components/deals.module.css";
import { dealTabOf } from "@/features/deals/lib/deals";

/**
 * Props of {@link DealPage}.
 */
export interface DealPageProps {
    /** Draws the chat of the deal: the chats are another feature, which the application puts in here. */
    readonly discussion: (chatId: string) => ReactNode;
}

/**
 * A deal: its documents with the offered files, its discussion, its people and its timeline.
 * @param props The props.
 * @returns The page.
 */
export function DealPage({ discussion }: DealPageProps) {
    const { id = "" } = useParams();
    const deal = useQuery(dealQuery(id));
    if (deal.isPending) {
        return <SkeletonPage />;
    }

    // A refresh that merely failed keeps what is shown; a refusal means the deal is gone or no longer the person's.
    if (!deal.data || isRefusal(deal.error)) {
        return <DealMissing error={deal.error} />;
    }

    return <DealView key={deal.data.id} deal={deal.data} discussion={discussion} />;
}

/**
 * The loaded deal.
 * @param props The deal and its chat.
 * @returns The view.
 */
function DealView({ deal, discussion }: DealPageProps & { readonly deal: DealRoomDto }) {
    const { t } = useLingui();
    const [params] = useViewParams();
    const tab = dealTabOf(params.get("tab"), deal.chatId !== null);
    const documents = useQuery(dealDocumentsQuery(deal.id)).data?.items.length;
    const members = useQuery(dealMembersQuery(deal.id)).data?.length;
    const waiting = useQuery(dealOffersQuery(deal.id)).data?.items.filter((offer) => offer.canDecline).length ?? 0;
    const address = `/deals/${deal.id}`;

    return (
        <>
            <PageHeader
                title={deal.name}
                breadcrumbs={[{ text: t`Угоди`, to: "/deals" }, { text: deal.name }]}
                actions={<DealActions deal={deal} />}
            >
                <div className={layout.cluster}>
                    <Badge tone={deal.state === "Open" ? "success" : "outline"}>{t(dealRoomStateNames[deal.state])}</Badge>
                    {deal.myRole === "Lead" && <Badge>{t(dealRoomRoleNames.Lead)}</Badge>}
                    {deal.isGuest && <Badge tone="outline">{t`Ви гість`}</Badge>}
                    {waiting > 0 && <Badge tone="warning">{t`Файлів на розгляд: ${waiting}`}</Badge>}
                </div>
            </PageHeader>

            <Tabs label={t`Розділи угоди`}>
                <Tab to={address} active={tab === "documents"} icon={FileText}>
                    {documents === undefined ? t`Документи` : t`Документи (${documents})`}
                </Tab>
                {deal.chatId && (
                    <Tab to={`${address}?tab=discussion`} active={tab === "discussion"} icon={MessagesSquare}>
                        {t`Обговорення`}
                    </Tab>
                )}
                <Tab to={`${address}?tab=members`} active={tab === "members"} icon={Users}>
                    {members === undefined ? t`Учасники` : t`Учасники (${members})`}
                </Tab>
                <Tab to={`${address}?tab=timeline`} active={tab === "timeline"} icon={History}>
                    {t`Хронологія`}
                </Tab>
            </Tabs>

            <div className={layout.stackLg}>
                {deal.state !== "Open" && tab !== "timeline" && (
                    <Alert title={deal.state === "Closed" ? t`Угоду закрито` : t`Угода в архіві`}>
                        {deal.state === "Closed"
                            ? t`Документи й листування можна читати, але не можна додати нові.`
                            : t`Її бачать лише працівники організації. Додати нове не можна.`}
                    </Alert>
                )}
                {tab === "documents" && (
                    <div className={layout.split}>
                        <div className={layout.stackLg}>
                            <DealDocuments deal={deal} />
                            <DealOffers deal={deal} />
                        </div>
                        <DealFacts deal={deal} />
                    </div>
                )}
                {tab === "discussion" && deal.chatId && (
                    <section className={styles.discussion} aria-label={t`Обговорення`}>
                        {discussion(deal.chatId)}
                    </section>
                )}
                {tab === "members" && <DealMembers deal={deal} />}
                {tab === "timeline" && <DealTimeline deal={deal} />}
            </div>
        </>
    );
}
