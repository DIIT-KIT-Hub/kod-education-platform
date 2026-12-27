import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Download } from "lucide-react";
import { apiUrl } from "@/shared/api/organization";
import type { DocumentDetailsDto, LongTermCopyDto } from "@/shared/api/schema";
import { formatDate, formatDateTime, formatFileSize } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { longTermCopiesQuery } from "@/features/documents/api/documentCardApi";
import { copyAbsenceTexts, copyFailureTexts, showsCopies } from "@/features/documents/lib/longTermCopies";
import styles from "./LongTermCopies.module.css";
import { PagedItems } from "@/shared/ui/PagedItems";

/**
 * Props of {@link LongTermCopies}.
 */
export interface LongTermCopiesProps {
    /** The document. */
    readonly document: Pick<DocumentDetailsDto, "id" | "signatures">;
}

/**
 * The long-term copies of the signed files of a document beside the originals, which never change, or why there is none.
 * @param props The props.
 * @returns The card; nothing while the service is off and for whom the server tells nothing.
 */
export function LongTermCopies({ document }: LongTermCopiesProps) {
    const { t } = useLingui();
    const found = useQuery(longTermCopiesQuery(document.id));
    if (!showsCopies(found.data)) {
        return null;
    }

    const { absence, copies } = found.data;
    return (
        <Card title={t`Довгострокове зберігання`}>
            {copies.length > 0 ? (
                <PagedItems items={copies}>
                    {(shown) => (
                        <ul className={styles.copies}>
                            {shown.map((copy) => (
                                <li key={copy.signatureId} className={styles.copy}>
                                    {copies.length > 1 && (
                                        <h3 className={styles.signer}>
                                            {document.signatures.find(({ id }) => id === copy.signatureId)?.certificate.subjectFullName}
                                        </h3>
                                    )}
                                    <CopyFiles documentId={document.id} copy={copy} />
                                </li>
                            ))}
                        </ul>
                    )}
                </PagedItems>
            ) : (
                absence && <p className={[layout.muted, styles.note].join(" ")}>{t(copyAbsenceTexts[absence])}</p>
            )}
        </Card>
    );
}

/**
 * Props of {@link CopyFiles}.
 */
interface CopyFilesProps {
    /** The document. */
    readonly documentId: string;
    /** The copy, or the attempts to make it. */
    readonly copy: LongTermCopyDto;
}

/**
 * The original of a signed file, its copy and what went wrong with it.
 * @param props The props.
 * @returns The files.
 */
function CopyFiles({ documentId, copy }: CopyFilesProps) {
    const { t } = useLingui();
    const { failure, failedAt, isDamaged, renewAt, size, sha256 } = copy;
    const address = `/api/v1/documents/${documentId}/signatures/${copy.signatureId}`;
    const nextDay = renewAt && failure !== "Lapsed" ? formatDate(renewAt) : null;
    const attempt = failedAt ? formatDateTime(failedAt) : null;
    return (
        <>
            <div className={styles.file}>
                <span className={styles.text}>
                    <span className={styles.name}>
                        {failure === "OriginalDamaged" ? t`Оригінал з підписами` : t`Оригінал з підписами — не змінювався`}
                    </span>
                </span>
                <ButtonLink href={apiUrl(`${address}/file`)} download="" variant="secondary" size="sm" icon={Download}>
                    {t`Завантажити оригінал`}
                </ButtonLink>
            </div>
            {sha256 && (
                <div className={styles.file}>
                    <span className={styles.text}>
                        <span className={styles.name}>{t`Довгострокова копія`}</span>
                        {size !== null && <span className={[layout.textSm, layout.muted].join(" ")}>{formatFileSize(size)}</span>}
                        <StampsLine copy={copy} />
                        {nextDay && <span className={layout.textSm}>{t`Наступне продовження — до ${nextDay}`}</span>}
                        <span className={[layout.textXs, layout.muted, layout.mono].join(" ")}>{`SHA-256: ${sha256}`}</span>
                    </span>
                    {copy.isAvailable && (
                        <ButtonLink href={apiUrl(`${address}/long-term-copy`)} download="" size="sm" icon={Download}>
                            {t`Завантажити копію`}
                        </ButtonLink>
                    )}
                </div>
            )}
            {isDamaged && (
                <Alert title={t`Копію пошкоджено`}>{t`Завантажити її не можна. Кабінет створить копію знову з оригіналу.`}</Alert>
            )}
            {failure === "NotNeeded" && <p className={[layout.muted, styles.note].join(" ")}>{t(copyFailureTexts.NotNeeded)}</p>}
            {failure && failure !== "NotNeeded" && (
                <Alert title={sha256 ? t`Копію не продовжено` : t`Копію не створено`}>
                    <p>{t(copyFailureTexts[failure])}</p>
                    {attempt && <p className={layout.textSm}>{t`Остання спроба: ${attempt}`}</p>}
                </Alert>
            )}
        </>
    );
}

/**
 * How many archive time-stamps a copy holds, with the time and the service of the newest one.
 * @param props The copy.
 * @returns The line.
 */
function StampsLine({ copy }: { readonly copy: LongTermCopyDto }) {
    const { t } = useLingui();
    const { stampCount, lastStampedAt, authority } = copy;
    const moment = formatDateTime(lastStampedAt);
    return (
        <span className={layout.textSm}>
            {lastStampedAt && authority
                ? t`Архівних позначок часу: ${stampCount}. Остання — ${moment}, служба ${authority}`
                : t`Архівних позначок часу: ${stampCount}`}
        </span>
    );
}
