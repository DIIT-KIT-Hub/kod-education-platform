import { useLingui } from "@lingui/react/macro";
import { Ban, Check, Hourglass, Users, X, type LucideIcon } from "lucide-react";
import { useRef, useState } from "react";
import type { DocumentDetailsDto, DocumentSignerItemDto, SignerStatus } from "@/shared/api/schema";
import { signerStatusNames, signingModeNames } from "@/shared/i18n/display";
import { formatDateTime } from "@/shared/i18n/format";
import { matchesWords, pageOf } from "@/shared/lib/pagedList";
import { revealTop } from "@/shared/lib/reveal";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Card } from "@/shared/ui/Card";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Icon } from "@/shared/ui/Icon";
import { Pager } from "@/shared/ui/Pager";
import { PersonName } from "@/shared/ui/PersonName";
import { SearchInput } from "@/shared/ui/SearchInput";
import { Timeline, TimelineItem, type TimelineState } from "@/shared/ui/Timeline";
import styles from "./SigningRoute.module.css";

/** How many signers the route shows at once. */
const pageSize = 10;

/** The marks of the signers of a parallel route, whose numbers would show an order that does not exist. */
const signerIcons: Record<SignerStatus, LucideIcon> = { Pending: Hourglass, Signed: Check, Rejected: X };

/**
 * The signing route of a document: who signs, in which order and what each has done. A long route is read page by page
 * and searched by name; it opens where the document stands now (whoever refused it, else the first it waits for).
 * @param props The document.
 * @returns The card.
 */
export function SigningRoute({ document }: { readonly document: DocumentDetailsDto }) {
    const { t } = useLingui();
    const card = useRef<HTMLElement>(null);
    const [term, setTerm] = useState("");
    // Null until the person turns a page: the route follows the document then.
    const [chosen, setChosen] = useState<number | null>(null);
    const { signers } = document;
    const parallel = document.signingMode === "Parallel";
    const rejected = document.status === "Rejected";
    const signedCount = signers.filter((signer) => signer.status === "Signed").length;
    const signersCount = signers.length;

    /**
     * Whether the document waits for this signer now: anyone who has not signed, or only the next one of a sequential route.
     * @param signer The signer.
     * @returns True on their turn.
     */
    const isTurnOf = (signer: DocumentSignerItemDto): boolean =>
        document.status === "InSigning" &&
        signer.status === "Pending" &&
        (parallel || !signers.some((other) => other.status === "Pending" && other.order < signer.order));

    /**
     * The state of a signer on the timeline.
     * @param signer The signer.
     * @returns The state.
     */
    const stateOf = (signer: DocumentSignerItemDto): TimelineState =>
        signer.status === "Signed" ? "done" : signer.status === "Rejected" ? "failed" : isTurnOf(signer) ? "current" : "pending";

    /**
     * What a signer did, or what the document waits for from them.
     * @param signer The signer.
     * @returns The text.
     */
    const statusOf = (signer: DocumentSignerItemDto): string => {
        if (signer.status !== "Pending") {
            return t(signerStatusNames[signer.status]);
        }

        switch (document.status) {
            case "InSigning":
                return isTurnOf(signer) ? t`Очікується підпис` : t`Очікує своєї черги`;
            case "Draft":
                return t`Ще не надіслано`;
            default:
                return t`Не підписано`;
        }
    };

    const found = term ? signers.filter((signer) => matchesWords(`${signer.fullName} ${signer.position ?? ""}`, term)) : signers;
    const standing = term ? 0 : signers.findIndex((signer) => signer.status === "Rejected" || isTurnOf(signer));
    const shown = pageOf(found, chosen ?? Math.floor(Math.max(standing, 0) / pageSize) + 1, pageSize);

    return (
        <Card
            ref={card}
            title={t`Маршрут підписання`}
            subtitle={
                document.status === "Draft" || signersCount === 0
                    ? t(signingModeNames[document.signingMode])
                    : `${t(signingModeNames[document.signingMode])} · ${t`підписали ${signedCount} з ${signersCount}`}`
            }
        >
            {signersCount > pageSize && (
                <div className={styles.search}>
                    <SearchInput
                        value={term}
                        placeholder={t`Прізвище, ім'я або посада`}
                        onSearch={(next) => {
                            setTerm(next);
                            setChosen(null);
                        }}
                    />
                </div>
            )}
            {signersCount === 0 ? (
                <EmptyState
                    icon={Users}
                    title={t`Підписантів не додано`}
                    text={document.actions.canEdit ? t`Відредагуйте документ, щоб додати їх і надіслати його на підпис.` : undefined}
                />
            ) : found.length === 0 ? (
                <p className={layout.muted} role="status">
                    {t`Нікого не знайдено`}
                </p>
            ) : (
                <Timeline unordered={parallel}>
                    {shown.items.map((signer) => (
                        <TimelineItem
                            key={signer.userId}
                            state={stateOf(signer)}
                            marker={parallel ? <Icon icon={signerIcons[signer.status]} size="sm" /> : signer.order}
                        >
                            <PersonName name={signer.fullName} photoId={signer.photoId} meta={signer.position ?? undefined} />
                            <span className={[layout.textSm, layout.muted].join(" ")}>
                                {statusOf(signer)}
                                {signer.decidedAt && ` · ${formatDateTime(signer.decidedAt)}`}
                            </span>
                            {/* While the document is rejected, the reason stands at the top of the card. */}
                            {signer.comment && !rejected && (
                                <Alert tone="outline" icon={Ban}>
                                    {signer.comment}
                                </Alert>
                            )}
                        </TimelineItem>
                    ))}
                </Timeline>
            )}
            <Pager
                page={shown.page}
                pageSize={pageSize}
                totalCount={shown.totalCount}
                onPage={(page) => {
                    setChosen(page);
                    revealTop(card.current);
                }}
            />
        </Card>
    );
}
