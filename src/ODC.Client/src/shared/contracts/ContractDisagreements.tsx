import { useLingui } from "@lingui/react/macro";
import { FilePlus, Pencil } from "lucide-react";
import { useState } from "react";
import { Link } from "react-router";
import type { ContractDisagreementsDto } from "@/shared/api/schema";
import { documentLinkNames, documentStatusNames, numberLabel } from "@/shared/i18n/display";
import { formatDate } from "@/shared/i18n/format";
import { pageOf } from "@/shared/lib/pagedList";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Pager } from "@/shared/ui/Pager";
import { DisagreementBadge } from "./DisagreementBadge";
import { DisagreementNoteDialog } from "./DisagreementNoteDialog";
import styles from "./Contract.module.css";

/** How many protocols are shown at a time. */
const pageSize = 10;

/**
 * Props of {@link ContractDisagreements}.
 */
export interface ContractDisagreementsProps {
    /** The document of the contract. */
    readonly documentId: string;
    /** The disagreements as the person sees them. */
    readonly disagreements: ContractDisagreementsDto;
    /** When the shown card was changed; null without terms, and then there is no note to change. */
    readonly shownChangedAt: string | null;
}

/**
 * The disagreements on a contract: their state, the protocols the person sees and the note of whoever keeps the contract. A
 * reader who can do nothing about them sees the part only when there is something to read.
 * @param props The props.
 * @returns The part of the card, or nothing.
 */
export function ContractDisagreements({ documentId, disagreements, shownChangedAt }: ContractDisagreementsProps) {
    const { t } = useLingui();
    const [editing, setEditing] = useState(false);
    const [page, setPage] = useState(1);
    const { state, since, protocols, note, canNote, canAddProtocol } = disagreements;
    const hasNote = canNote && shownChangedAt !== null;
    if (protocols.length === 0 && !note && !hasNote && !canAddProtocol) {
        return null;
    }

    const shown = pageOf(protocols, page, pageSize);
    const day = since ? formatDate(since) : "";
    return (
        <section className={styles.part}>
            <h3 className={styles.heading}>{t`Розбіжності`}</h3>
            {state === "None" ? (
                <p className={[layout.textSm, layout.muted].join(" ")}>
                    {protocols.length > 0 ? t`Чинних протоколів розбіжностей немає.` : t`Протоколів розбіжностей немає.`}
                </p>
            ) : (
                <div className={layout.cluster}>
                    <DisagreementBadge state={state} />
                    {day && <span className={[layout.textSm, layout.muted].join(" ")}>{t`з ${day}`}</span>}
                </div>
            )}
            {protocols.length > 0 && (
                <ul className={styles.related}>
                    {shown.items.map((protocol) => (
                        <li key={`${protocol.id}-${protocol.kind}`}>
                            <span className={styles.text}>
                                <span className={[layout.textSm, layout.muted].join(" ")}>
                                    {t(documentLinkNames[protocol.kind].incoming)}
                                </span>
                                <Link className={layout.link} to={`/documents/${protocol.id}`}>
                                    {protocol.title}
                                </Link>
                                <span className={[layout.textSm, layout.muted].join(" ")}>
                                    {t(numberLabel(protocol.registrationNumber))}
                                </span>
                            </span>
                            <Badge>{t(documentStatusNames[protocol.status])}</Badge>
                        </li>
                    ))}
                </ul>
            )}
            <Pager page={shown.page} pageSize={pageSize} totalCount={shown.totalCount} onPage={setPage} />
            {note && <p className={styles.notes}>{note}</p>}
            {(canAddProtocol || hasNote) && (
                <div className={layout.cluster}>
                    {canAddProtocol && (
                        <ButtonLink to={`/documents/new?disagreementsTo=${documentId}`} variant="secondary" size="sm" icon={FilePlus}>
                            {t`Створити протокол розбіжностей`}
                        </ButtonLink>
                    )}
                    {canAddProtocol && state === "Raised" && (
                        <ButtonLink to={`/documents/new?settlementTo=${documentId}`} variant="secondary" size="sm" icon={FilePlus}>
                            {t`Створити протокол узгодження`}
                        </ButtonLink>
                    )}
                    {hasNote && (
                        <Button variant="secondary" size="sm" icon={Pencil} onClick={() => setEditing(true)}>
                            {note ? t`Змінити нотатку` : t`Додати нотатку`}
                        </Button>
                    )}
                </div>
            )}
            {editing && shownChangedAt && (
                <DisagreementNoteDialog
                    documentId={documentId}
                    note={note}
                    shownChangedAt={shownChangedAt}
                    onClose={() => setEditing(false)}
                />
            )}
        </section>
    );
}
