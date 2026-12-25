import { useLingui } from "@lingui/react/macro";
import type { UseQueryResult } from "@tanstack/react-query";
import { X } from "lucide-react";
import { Link } from "react-router";
import { loadErrorMessage } from "@/shared/api/loadErrors";
import type { DocumentDetailsDto, SignatureProfileDto } from "@/shared/api/schema";
import { packagingNames } from "@/shared/i18n/display";
import { signatureName } from "@/shared/signing/formats";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Checkbox } from "@/shared/ui/Checkbox";
import { Skeleton, SkeletonGroup } from "@/shared/ui/Skeleton";
import type { DocumentOnList } from "@/features/documents/api/severalDocumentsApi";
import styles from "./SeveralDocuments.module.css";

/**
 * A document of the review: its row and its card.
 */
export interface ReviewedDocument {
    /** The row. */
    readonly item: DocumentOnList;
    /** The card, as it is loaded. */
    readonly card: Pick<UseQueryResult<DocumentDetailsDto>, "data" | "error">;
}

/**
 * Props of {@link SigningReview}.
 */
export interface SigningReviewProps {
    /** The documents. */
    readonly documents: readonly ReviewedDocument[];
    /** Whether the person said that they looked through the list. */
    readonly agreed: boolean;
    /** Called when they say so or take it back. */
    readonly onAgree: (agreed: boolean) => void;
    /** Takes a chosen document off the list with its annexes; left out when the list may not change. */
    readonly onRemove?: ((chosenId: string) => void) | undefined;
}

/**
 * What will be signed: every document with its number, title, file and the format its route asks for, a link to read it,
 * and the person's word that they looked through the list.
 * @param props The props.
 * @returns The review.
 */
export function SigningReview({ documents, agreed, onAgree, onRemove }: SigningReviewProps) {
    const { t } = useLingui();
    const count = documents.length;
    // Nobody can have looked through a list that is still being read.
    const loaded = documents.every(({ card }) => card.data !== undefined);

    /**
     * Names the signature of a route.
     * @param signature The signature.
     * @returns The format, its level, for CAdES where the signature is kept, and whether it is for recipients in the EU.
     */
    function describeSignature({ format, packaging, level, international }: SignatureProfileDto): string {
        const name = signatureName(format, level) + (international ? ` · ${t`для ЄС`}` : "");
        return format === "CAdES" ? `${name} · ${t(packagingNames[packaging])}` : name;
    }

    return (
        <div className={layout.stack}>
            <p>
                {t`Документів до підписання: ${count}. Кожен матиме окремий підпис у форматі, який задав його автор. Прочитайте документи, перш ніж підписувати.`}
            </p>
            <ul className={styles.list}>
                {documents.map(({ item, card }, index) => {
                    const { data, error } = card;
                    const title = data?.title ?? item.title;
                    const number = item.registrationNumber;
                    // The annexes leave the list with the document they came with: the first of them has the button.
                    const removable = onRemove && documents[index - 1]?.item.chosenId !== item.chosenId;
                    return (
                        <li key={item.id} className={styles.row}>
                            <div className={styles.about}>
                                <Link className={layout.link} to={`/documents/${item.id}`} target="_blank" rel="noreferrer">
                                    {title}
                                    <span className={layout.visuallyHidden}> {t`(відкриється в новій вкладці)`}</span>
                                </Link>
                                <span className={[layout.textSm, layout.muted].join(" ")}>
                                    {t`№ ${number}`} · {item.id === item.chosenId ? t`Ваш підпис` : t`Додаток, Ваш підпис`}
                                </span>
                                {data && (
                                    <span className={[layout.textSm, layout.muted].join(" ")}>
                                        {data.file.fileName} · {describeSignature(data.signature)}
                                    </span>
                                )}
                                {!data && !error && (
                                    <SkeletonGroup>
                                        <Skeleton width="60%" />
                                    </SkeletonGroup>
                                )}
                                {!data && error && <span className={styles.problem}>{loadErrorMessage(error)}</span>}
                                {data && !data.actions.canSign && (
                                    <span className={styles.problem}>
                                        {onRemove
                                            ? t`Документ уже не очікує на Ваш підпис. Приберіть його з переліку.`
                                            : t`Документ уже не очікує на Ваш підпис. Закрийте вікно й відкрийте його знову.`}
                                    </span>
                                )}
                            </div>
                            {removable && (
                                <Button variant="ghost" size="sm" icon={X} iconOnly onClick={() => onRemove(item.chosenId)}>
                                    {t`Прибрати ${title}`}
                                </Button>
                            )}
                        </li>
                    );
                })}
            </ul>
            <Checkbox checked={agreed} disabled={!loaded} onChange={(event) => onAgree(event.currentTarget.checked)}>
                {t`Я переглянув(ла) перелік і підписую ці документи`}
            </Checkbox>
        </div>
    );
}
