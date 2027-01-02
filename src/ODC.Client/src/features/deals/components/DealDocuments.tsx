import { Plural, useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { ArrowDown, ArrowUp, Ellipsis, Eye, EyeOff, FilePlus2, FileText, FileX2 } from "lucide-react";
import { useState } from "react";
import { Link } from "react-router";
import { isGone } from "@/shared/api/loadErrors";
import type { DealRoomDocumentDto, DealRoomDto } from "@/shared/api/schema";
import { documentStatusNames, numberLabel } from "@/shared/i18n/display";
import { insideQuotes } from "@/shared/lib/quotes";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { EmptyState } from "@/shared/ui/EmptyState";
import { MenuButton, type MenuAction } from "@/shared/ui/MenuButton";
import { PagedItems } from "@/shared/ui/PagedItems";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { dealDocumentsQuery, dealsApi } from "@/features/deals/api/dealsApi";
import { useDealChange } from "@/features/deals/hooks/useDealChange";
import { placeAfterMove } from "@/features/deals/lib/deals";
import { AddDocumentDialog } from "./AddDocumentDialog";
import styles from "./deals.module.css";

/** What may be done with a document in a deal. */
type DocumentAction = "show" | "hide" | "up" | "down" | "remove";

/**
 * The documents of a deal the person sees. Whoever leads an open deal adds them, puts them in order, shows a draft before
 * it is sent and takes them out.
 * @param props The deal.
 * @returns The card.
 */
export function DealDocuments({ deal }: { readonly deal: DealRoomDto }) {
    const { t } = useLingui();
    const run = useDealChange();
    const documents = useQuery(dealDocumentsQuery(deal.id));
    const [adding, setAdding] = useState(false);
    const [busy, setBusy] = useState<string | null>(null);
    const canChange = deal.canLead && deal.state === "Open";
    const data = isGone(documents.error) ? undefined : documents.data;
    const items = data?.items ?? [];

    /**
     * Carries out an action with a document.
     * @param document The document.
     * @param action The action.
     */
    async function act({ documentId, title }: DealRoomDocumentDto, action: DocumentAction): Promise<void> {
        const name = insideQuotes(title);
        if (action === "remove") {
            const agreed = await confirm({
                title: t`Вилучити документ з угоди?`,
                text: t`Учасники, які бачили «${name}» лише завдяки угоді, більше не зможуть його відкрити. Сам документ залишиться в кабінеті.`,
                confirmText: t`Вилучити`,
                danger: true,
            });
            if (!agreed) {
                return;
            }
        }

        if (action === "show") {
            const agreed = await confirm({
                title: t`Показати чернетку учасникам?`,
                text: t`Усі учасники угоди, гості теж, зможуть прочитати «${name}» ще до надсилання за маршрутом.`,
                confirmText: t`Показати чернетку`,
            });
            if (!agreed) {
                return;
            }
        }

        setBusy(documentId);
        switch (action) {
            case "remove":
                await run(() => dealsApi.removeDocument(deal.id, documentId), t`Документ вилучено з угоди`);
                break;
            case "show":
                await run(() => dealsApi.updateDocument(deal.id, documentId, { showsDraft: true }), t`Учасники бачать чернетку`);
                break;
            case "hide":
                await run(() => dealsApi.updateDocument(deal.id, documentId, { showsDraft: false }), t`Чернетку приховано від учасників`);
                break;
            default: {
                const position = placeAfterMove(items, documentId, action === "up" ? -1 : 1);
                if (position !== null) {
                    await run(() => dealsApi.updateDocument(deal.id, documentId, { position }));
                }
            }
        }

        setBusy(null);
    }

    /**
     * What may be done with a document now.
     * @param document The document.
     * @returns The actions.
     */
    function actionsOf({ documentId, status, showsDraft, canShowDraft, canRemove }: DealRoomDocumentDto): MenuAction<DocumentAction>[] {
        const draft: MenuAction<DocumentAction> = showsDraft
            ? { value: "hide", label: t`Приховати чернетку`, icon: EyeOff }
            : { value: "show", label: t`Показати чернетку`, icon: Eye };
        return [
            ...(canChange && canShowDraft && status === "Draft" ? [draft] : []),
            ...(canChange && placeAfterMove(items, documentId, -1) !== null
                ? [{ value: "up" as const, label: t`Перемістити вище`, icon: ArrowUp }]
                : []),
            ...(canChange && placeAfterMove(items, documentId, 1) !== null
                ? [{ value: "down" as const, label: t`Перемістити нижче`, icon: ArrowDown }]
                : []),
            ...(canRemove ? [{ value: "remove" as const, label: t`Вилучити з угоди`, icon: FileX2 }] : []),
        ];
    }

    const addButton = canChange && (
        <Button icon={FilePlus2} onClick={() => setAdding(true)}>
            {t`Додати документ`}
        </Button>
    );
    return (
        <Card title={t`Документи угоди`} actions={items.length > 0 && addButton}>
            {documents.isPending && <SkeletonList rows={3} />}
            {data && items.length === 0 && (
                <EmptyState
                    icon={FileText}
                    title={t`Документів ще немає`}
                    text={
                        canChange
                            ? t`Додайте документ: учасники прочитають його, щойно Ви надішлете його за маршрутом або покажете чернетку.`
                            : t`Тут з'являться документи, які ведучий додасть до угоди.`
                    }
                >
                    {addButton}
                </EmptyState>
            )}
            {items.length > 0 && (
                <PagedItems items={items}>
                    {(shown) => (
                        <ul className={styles.sheets}>
                            {shown.map((item) => {
                                const actions = actionsOf(item);
                                return (
                                    <li key={item.documentId} className={styles.sheet}>
                                        <span className={styles.sheetText}>
                                            <Link className={layout.link} to={`/documents/${item.documentId}`}>
                                                {item.title}
                                            </Link>
                                            <span className={[layout.textSm, layout.muted].join(" ")}>
                                                {[
                                                    t(numberLabel(item.registrationNumber)),
                                                    item.type.name,
                                                    item.annexCount > 0 && t`Додатків: ${item.annexCount}`,
                                                ]
                                                    .filter(Boolean)
                                                    .join(" · ")}
                                            </span>
                                        </span>
                                        <span className={layout.cluster}>
                                            {item.awaitedRole && <Badge tone="inverse">{t`Чекає на Вас`}</Badge>}
                                            {item.status === "Draft" && (
                                                <Badge tone={item.showsDraft ? "outline" : "dashed"}>
                                                    {item.showsDraft ? t`Учасники бачать чернетку` : t`Учасники ще не бачать`}
                                                </Badge>
                                            )}
                                            <Badge>{t(documentStatusNames[item.status])}</Badge>
                                        </span>
                                        {actions.length > 0 && (
                                            <MenuButton
                                                label={t`Дії`}
                                                menuLabel={t`Дії з документом: ${item.title}`}
                                                icon={Ellipsis}
                                                actions={actions}
                                                busy={busy === item.documentId}
                                                disabled={busy !== null && busy !== item.documentId}
                                                onChoose={(action) => void act(item, action)}
                                            />
                                        )}
                                    </li>
                                );
                            })}
                        </ul>
                    )}
                </PagedItems>
            )}
            {data && data.hiddenCount > 0 && (
                <p className={[layout.textSm, layout.muted].join(" ")}>
                    <Plural
                        value={data.hiddenCount}
                        one="Ще # документ Вам не видно: це чужа чернетка."
                        few="Ще # документи Вам не видно: це чужі чернетки."
                        many="Ще # документів Вам не видно: це чужі чернетки."
                        other="Ще # документа Вам не видно: це чужі чернетки."
                    />
                </p>
            )}
            {adding && <AddDocumentDialog roomId={deal.id} onClose={() => setAdding(false)} />}
        </Card>
    );
}
