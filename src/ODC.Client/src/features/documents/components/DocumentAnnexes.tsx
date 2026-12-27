import { Plural, useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Award, Download, Signature } from "lucide-react";
import { Link } from "react-router";
import { isGone } from "@/shared/api/loadErrors";
import { apiUrl } from "@/shared/api/organization";
import type { AnnexDto } from "@/shared/api/schema";
import { numberLabel } from "@/shared/i18n/display";
import { formatFileSize } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { annexesQuery } from "@/features/documents/api/annexesApi";
import styles from "./Annexes.module.css";
import { DocumentStatusBadge } from "./DocumentStatusBadge";
import { PagedItems } from "@/shared/ui/PagedItems";

/**
 * The annexes on the card of their main document: how far the signatures of each one are, its file and its own card.
 * @param props The main document.
 * @returns The card.
 */
export function DocumentAnnexes({ documentId }: { readonly documentId: string }) {
    const { t } = useLingui();
    const annexes = useQuery(annexesQuery(documentId));

    // The reason of a failure is a toast (the query cache); a reload that failed keeps the annexes already shown.
    const data = annexes.data;
    if (annexes.isError && (data === undefined || isGone(annexes.error))) {
        return null;
    }

    return (
        <Card title={t`Додатки`} subtitle={t`Проходять маршрут разом із документом.`}>
            {data === undefined ? (
                <SkeletonList rows={2} />
            ) : (
                <PagedItems items={data}>
                    {(shown, offset) => (
                        <ol start={offset + 1} className={styles.list}>
                            {shown.map((annex) => (
                                <AnnexRow key={annex.id} annex={annex} />
                            ))}
                        </ol>
                    )}
                </PagedItems>
            )}
        </Card>
    );
}

/**
 * An annex on the card.
 * @param props The annex.
 * @returns The row.
 */
function AnnexRow({ annex }: { readonly annex: AnnexDto }) {
    const { t } = useLingui();
    const { title, registrationNumber, signedCount, signersCount, combinedSignatureId } = annex;
    const address = `/api/v1/documents/${annex.id}`;
    const waits = annex.canSign || annex.canSeal;
    return (
        <li className={styles.annex}>
            <span className={styles.text}>
                <Link className={layout.link} to={`/documents/${annex.id}`}>
                    {title}
                </Link>
                <span className={[layout.textSm, layout.muted].join(" ")}>
                    {t(numberLabel(registrationNumber))} · {annex.file.fileName} · {formatFileSize(annex.file.size)}
                </span>
                {signersCount > 0 && annex.status !== "Draft" && (
                    <span className={[layout.textSm, layout.muted].join(" ")}>{t`Підписано: ${signedCount} з ${signersCount}`}</span>
                )}
            </span>
            {waits ? (
                <Badge tone="inverse" icon={annex.canSeal ? Award : Signature}>
                    {annex.canSeal ? t`Печатка організації` : t`Ваш підпис`}
                </Badge>
            ) : (
                <DocumentStatusBadge status={annex.status} />
            )}
            <span className={styles.actions}>
                <ButtonLink
                    href={apiUrl(combinedSignatureId ? `${address}/signatures/${combinedSignatureId}/file` : `${address}/file`)}
                    download=""
                    variant="secondary"
                    size="sm"
                    icon={Download}
                >
                    {combinedSignatureId ? t`Завантажити з підписами` : t`Завантажити`}
                    <span className={layout.visuallyHidden}>: {title}</span>
                </ButtonLink>
            </span>
        </li>
    );
}

/**
 * The badge of a document in the register: how many annexes go along the route with it.
 * @param props The number of annexes.
 * @returns The badge, or nothing for a document without any.
 */
export function AnnexCountBadge({ count }: { readonly count: number }) {
    return count > 0 ? (
        <Badge tone="outline">
            <Plural value={count} one="+# додаток" few="+# додатки" many="+# додатків" other="+# додатка" />
        </Badge>
    ) : null;
}
