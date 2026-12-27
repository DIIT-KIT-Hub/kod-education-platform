import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Link2, Trash2 } from "lucide-react";
import { useState } from "react";
import { isGone } from "@/shared/api/loadErrors";
import { Link } from "react-router";
import { describeError } from "@/shared/api/problem";
import type { DestroyedLinkDto, DocumentLinkDto } from "@/shared/api/schema";
import { documentLinkNames, numberLabel } from "@/shared/i18n/display";
import { formatDay } from "@/shared/i18n/format";
import { insideQuotes } from "@/shared/lib/quotes";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { documentKeys } from "@/features/documents/api/documentsApi";
import { documentLinksApi, documentLinksQuery } from "@/features/documents/api/documentTypesApi";
import { AddLinkDialog } from "./AddLinkDialog";
import styles from "./DocumentLinks.module.css";
import { DocumentStatusBadge } from "./DocumentStatusBadge";
import { PagedItems } from "@/shared/ui/PagedItems";

/**
 * The documents a document is linked to, in both directions: what it replaces, belongs to or answers, and what replaces
 * it, is its annex or answers it. Only the documents the reader sees are here; whoever may change the document adds and
 * removes the links it makes. A linked document that was destroyed keeps its number, its title and the act.
 * @param props The document.
 * @returns The card; nothing without links for whoever may not add one.
 */
export function DocumentLinks({ documentId }: { readonly documentId: string }) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const links = useQuery(documentLinksQuery(documentId));
    const [adding, setAdding] = useState(false);
    const [removing, setRemoving] = useState<string | null>(null);

    if (links.isPending) {
        return (
            <Card title={t`Пов'язані документи`}>
                <SkeletonList rows={2} />
            </Card>
        );
    }

    // The reason of a failure is a toast (the query cache); a reload that failed keeps the links already shown.
    const data = links.data;
    if (data === undefined || isGone(links.error) || (data.items.length + data.destroyed.length === 0 && !data.canEdit)) {
        return null;
    }

    const { items, destroyed, canEdit } = data;

    /**
     * Removes a link once the person confirms it.
     * @param link The link.
     */
    async function remove(link: DocumentLinkDto): Promise<void> {
        const title = insideQuotes(link.title);
        const agreed = await confirm({
            title: t`Прибрати зв'язок?`,
            text: t`Зв'язок із документом «${title}» зникне з обох карток. Самі документи не зміняться.`,
            confirmText: t`Прибрати зв'язок`,
            danger: true,
        });
        if (!agreed) {
            return;
        }

        setRemoving(link.id);
        try {
            await documentLinksApi.remove(documentId, link.id);
            toast(t`Зв'язок прибрано`);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося прибрати зв'язок. Спробуйте ще раз.`), { tone: "error" });
        }

        await queryClient.invalidateQueries({ queryKey: documentKeys.all });
        setRemoving(null);
    }

    return (
        <Card
            title={t`Пов'язані документи`}
            actions={
                canEdit && (
                    <Button variant="secondary" size="sm" icon={Link2} onClick={() => setAdding(true)}>
                        {t`Пов'язати документ`}
                    </Button>
                )
            }
        >
            {items.length + destroyed.length === 0 ? (
                <p className={[layout.textSm, layout.muted].join(" ")}>
                    {t`Зв'язків ще немає. Вкажіть, що цей документ замінює, до чого він додаток або на що відповідає.`}
                </p>
            ) : (
                <PagedItems items={[...items, ...destroyed]}>
                    {(shown) => (
                        <ul className={styles.links}>
                            {shown.map((link) =>
                                "actName" in link ? (
                                    <DestroyedLink key={link.id} link={link} />
                                ) : (
                                    <LinkedDocument
                                        key={link.id}
                                        link={link}
                                        canRemove={canEdit && !link.isIncoming}
                                        removing={removing}
                                        onRemove={() => void remove(link)}
                                    />
                                ),
                            )}
                        </ul>
                    )}
                </PagedItems>
            )}
            {canEdit && <AddLinkDialog documentId={documentId} open={adding} onClose={() => setAdding(false)} />}
        </Card>
    );
}

/**
 * Props of {@link LinkedDocument}.
 */
interface LinkedDocumentProps {
    /** The link. */
    readonly link: DocumentLinkDto;
    /** Whether the reader may remove it from here. */
    readonly canRemove: boolean;
    /** The link being removed now, or null. */
    readonly removing: string | null;
    /** Called to remove it. */
    readonly onRemove: () => void;
}

/**
 * A linked document: how it is linked, its title, number and status.
 * @param props The props.
 * @returns The row.
 */
function LinkedDocument({ link, canRemove, removing, onRemove }: LinkedDocumentProps) {
    const { t } = useLingui();
    const names = documentLinkNames[link.kind];
    const { title, registrationNumber } = link;
    return (
        <li className={styles.link}>
            <span className={styles.text}>
                <span className={[layout.textSm, layout.muted].join(" ")}>{t(link.isIncoming ? names.incoming : names.outgoing)}</span>
                <Link className={layout.link} to={`/documents/${link.documentId}`}>
                    {title}
                </Link>
                <span className={[layout.textSm, layout.muted].join(" ")}>{t(numberLabel(registrationNumber))}</span>
            </span>
            <DocumentStatusBadge status={link.status} />
            {canRemove && (
                <Button
                    variant="ghost"
                    size="sm"
                    iconOnly
                    icon={Trash2}
                    busy={removing === link.id}
                    disabled={removing !== null}
                    onClick={onRemove}
                >
                    {t`Прибрати зв'язок: ${title}`}
                </Button>
            )}
        </li>
    );
}

/**
 * A linked document that was destroyed: its number, its title and the act.
 * @param props The link.
 * @returns The row.
 */
function DestroyedLink({ link }: { readonly link: DestroyedLinkDto }) {
    const { t } = useLingui();
    const names = documentLinkNames[link.kind];
    const { registrationNumber, actName } = link;
    const day = formatDay(link.destroyedAt);
    return (
        <li className={styles.link}>
            <span className={styles.text}>
                <span className={[layout.textSm, layout.muted].join(" ")}>{t(link.isIncoming ? names.incoming : names.outgoing)}</span>
                <span>{link.title}</span>
                <span className={[layout.textSm, layout.muted].join(" ")}>{t`№ ${registrationNumber}`}</span>
                <span className={[layout.textSm, layout.muted].join(" ")}>{t`Знищено за актом ${actName}, ${day}`}</span>
            </span>
        </li>
    );
}
