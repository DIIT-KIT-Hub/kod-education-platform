import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { CircleCheck, CircleX, FilePlus, Pencil, RefreshCw } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { Link, useLocation } from "react-router";
import { isRefusal } from "@/shared/api/loadErrors";
import type { ContractChangeDto, ContractClosure, ContractDto, ContractSupplementDto, ContractTermsDto } from "@/shared/api/schema";
import { documentLinkNames, documentStatusNames } from "@/shared/i18n/display";
import { formatDateTime, formatDay } from "@/shared/i18n/format";
import { pageOf } from "@/shared/lib/pagedList";
import { revealTop } from "@/shared/lib/reveal";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { Icon } from "@/shared/ui/Icon";
import { Pager } from "@/shared/ui/Pager";
import { PersonName } from "@/shared/ui/PersonName";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { Timeline, TimelineItem } from "@/shared/ui/Timeline";
import { CloseContractDialog } from "./CloseContractDialog";
import { contractQuery } from "./contractsApi";
import { ContractDisagreements } from "./ContractDisagreements";
import { ContractStateBadge } from "./ContractStateBadge";
import { contractFieldNames, contractValue, formatMoney } from "./contractTerms";
import { ContractTermsDialog } from "./ContractTermsDialog";
import styles from "./Contract.module.css";

/** How many related documents, and how many changes, are shown at a time. */
const pageSize = 10;

/** The place on the page of the document other pages lead to. */
const anchor = "contract";

/**
 * What the open window does: saves the terms (from a supplementary agreement or without one), or closes the contract.
 */
type OpenWindow =
    | { readonly kind: "terms"; readonly basis: ContractSupplementDto | null }
    | { readonly kind: "close"; readonly closure: ContractClosure };

/**
 * The section of a contract on the card of its document: the terms, what may be done with them, the documents made to it and
 * what has changed. Whoever may not read the terms does not see the section.
 * @param props The document.
 * @returns The section, or nothing.
 */
export function ContractCard({ documentId }: { readonly documentId: string }) {
    const { t } = useLingui();
    const contract = useQuery(contractQuery(documentId));
    const place = useRef<HTMLDivElement>(null);
    const { hash } = useLocation();
    const loaded = contract.isSuccess;

    // A link to the section arrives before the section is loaded, so the browser finds nothing to scroll to.
    useEffect(() => {
        if (loaded && hash === `#${anchor}`) {
            revealTop(place.current);
        }
    }, [loaded, hash]);

    if (contract.isPending) {
        return (
            <Card title={t`Умови договору`}>
                <SkeletonList rows={3} media="none" />
            </Card>
        );
    }

    // A refresh that merely failed keeps the section with its open window.
    if (
        !contract.data ||
        isRefusal(contract.error) ||
        (!contract.data.terms &&
            !contract.data.canEdit &&
            contract.data.related.length === 0 &&
            contract.data.disagreements.protocols.length === 0)
    ) {
        return null;
    }

    return (
        <div ref={place} id={anchor}>
            <LoadedContract documentId={documentId} contract={contract.data} />
        </div>
    );
}

/**
 * The loaded section.
 * @param props The document and its contract.
 * @returns The card with its windows.
 */
function LoadedContract({ documentId, contract }: { readonly documentId: string; readonly contract: ContractDto }) {
    const { t } = useLingui();
    const [open, setOpen] = useState<OpenWindow | null>(null);
    const { terms, state, closing, changedAt, supplements, related, changes, canEdit, canClose } = contract;
    const day = closing ? formatDay(closing.day) : "";

    return (
        <Card
            title={t`Умови договору`}
            actions={
                (canEdit || canClose) && (
                    <div className={layout.cluster}>
                        {canEdit && (
                            <Button
                                variant="secondary"
                                size="sm"
                                icon={terms ? Pencil : FilePlus}
                                onClick={() => setOpen({ kind: "terms", basis: null })}
                            >
                                {terms ? t`Змінити умови` : t`Заповнити умови`}
                            </Button>
                        )}
                        {canClose && terms && (
                            <>
                                <Button
                                    variant="secondary"
                                    size="sm"
                                    icon={CircleCheck}
                                    onClick={() => setOpen({ kind: "close", closure: "Completed" })}
                                >
                                    {t`Позначити виконаним`}
                                </Button>
                                <Button
                                    variant="dangerQuiet"
                                    size="sm"
                                    icon={CircleX}
                                    onClick={() => setOpen({ kind: "close", closure: "Terminated" })}
                                >
                                    {t`Позначити розірваним`}
                                </Button>
                            </>
                        )}
                    </div>
                )
            }
        >
            <div className={layout.stack}>
                {supplements.map((supplement) => (
                    <SupplementOffer
                        key={supplement.id}
                        supplement={supplement}
                        onUpdate={() => setOpen({ kind: "terms", basis: supplement })}
                    />
                ))}
                {state && (
                    <div className={layout.cluster}>
                        <ContractStateBadge state={state} />
                        {closing && <span className={[layout.textSm, layout.muted].join(" ")}>{t`з ${day}`}</span>}
                    </div>
                )}
                {closing?.reason && <p className={styles.notes}>{closing.reason}</p>}
                {terms ? (
                    <Facts terms={terms} />
                ) : (
                    <p className={[layout.textSm, layout.muted].join(" ")}>
                        {t`Умов ще не заповнено. Без них договір не потрапить до реєстру, а кабінет не нагадає про строк.`}
                    </p>
                )}
                {related.length > 0 && <RelatedDocuments related={related} />}
                <ContractDisagreements documentId={documentId} disagreements={contract.disagreements} shownChangedAt={changedAt} />
                {changes.length > 0 && <Changes changes={changes} />}
            </div>
            {open?.kind === "terms" && (
                <ContractTermsDialog documentId={documentId} contract={contract} basis={open.basis} onClose={() => setOpen(null)} />
            )}
            {open?.kind === "close" && changedAt && (
                <CloseContractDialog
                    documentId={documentId}
                    closure={open.closure}
                    unsettled={contract.disagreements.state === "Raised"}
                    shownChangedAt={changedAt}
                    from={terms?.startsOn ?? terms?.signedOn ?? null}
                    onClose={() => setOpen(null)}
                />
            )}
        </Card>
    );
}

/**
 * Offers to carry the changes of a completed supplementary agreement over to the terms: the cabinet never does it by itself.
 * @param props The agreement and what the button does.
 * @returns The notice.
 */
function SupplementOffer({ supplement, onUpdate }: { readonly supplement: ContractSupplementDto; readonly onUpdate: () => void }) {
    const { t } = useLingui();
    const number = supplement.registrationNumber;
    return (
        <Alert tone="outline" icon={RefreshCw} title={t`Додаткову угоду № ${number} укладено`}>
            <p>{t`Якщо вона змінює суму, строк або інші умови, перенесіть зміни до картки договору.`}</p>
            <div className={layout.cluster}>
                <Button size="sm" onClick={onUpdate}>
                    {t`Оновити умови договору`}
                </Button>
                <Link className={layout.link} to={`/documents/${supplement.id}`}>
                    {supplement.title}
                </Link>
            </div>
        </Alert>
    );
}

/**
 * The terms as a list of facts; what is not filled in is left out.
 * @param props The terms.
 * @returns The list.
 */
function Facts({ terms }: { readonly terms: ContractTermsDto }) {
    const { t } = useLingui();
    const { startsOn, endsOn, responsible, prolongationMonths, noticeOn } = terms;
    const automatic = terms.prolongation === "Automatic";
    const money = terms.amount === null ? null : formatMoney(terms.amount, terms.currency);
    const months = prolongationMonths ?? 0;
    return (
        <DescriptionList
            items={[
                [t`Предмет договору`, terms.subject],
                [t`Номер договору`, terms.number],
                [t`Дата укладення`, terms.signedOn && formatDay(terms.signedOn)],
                [t`Сума`, money && (terms.includesVat ? t`${money} з ПДВ` : t`${money} без ПДВ`)],
                [t`Діє з`, startsOn && formatDay(startsOn)],
                [t`Діє до`, endsOn ? formatDay(endsOn) : t({ message: "безстроково", context: "contract" })],
                [t`Продовження`, automatic ? t`автоматично, щоразу на ${months} міс.` : null],
                [t`Останній день, щоб повідомити про непродовження`, noticeOn && formatDay(noticeOn)],
                [
                    t`Відповідальна особа`,
                    responsible && <PersonName key="responsible" name={responsible.fullName} photoId={responsible.photoId} />,
                ],
                [t`Відповідальний підрозділ`, terms.unit?.name],
                [
                    t`Нотатки`,
                    terms.notes && (
                        <span key="notes" className={styles.notes}>
                            {terms.notes}
                        </span>
                    ),
                ],
            ]}
        />
    );
}

/**
 * The documents made to the contract: supplementary agreements, acts and annexes the reader sees.
 * @param props The documents.
 * @returns The list.
 */
function RelatedDocuments({ related }: Pick<ContractDto, "related">) {
    const { t } = useLingui();
    const [page, setPage] = useState(1);
    const shown = pageOf(related, page, pageSize);
    return (
        <section className={styles.part}>
            <h3 className={styles.heading}>{t`Документи до договору`}</h3>
            <ul className={styles.related}>
                {shown.items.map((item) => {
                    const { registrationNumber } = item;
                    return (
                        <li key={`${item.id}-${item.kind}`}>
                            <span className={styles.text}>
                                <span className={[layout.textSm, layout.muted].join(" ")}>{t(documentLinkNames[item.kind].incoming)}</span>
                                <Link className={layout.link} to={`/documents/${item.id}`}>
                                    {item.title}
                                </Link>
                                <span className={[layout.textSm, layout.muted].join(" ")}>{t`№ ${registrationNumber}`}</span>
                            </span>
                            <Badge>{t(documentStatusNames[item.status])}</Badge>
                        </li>
                    );
                })}
            </ul>
            <Pager page={shown.page} pageSize={pageSize} totalCount={shown.totalCount} onPage={setPage} />
        </section>
    );
}

/**
 * What changed in the terms, the newest first, each with who did it and what it was based on.
 * @param props The changes.
 * @returns The timeline.
 */
function Changes({ changes }: { readonly changes: readonly ContractChangeDto[] }) {
    const { t } = useLingui();
    const [page, setPage] = useState(1);
    const shown = pageOf(changes, page, pageSize);
    return (
        <section className={styles.part}>
            <h3 className={styles.heading}>{t`Зміни умов`}</h3>
            <Timeline>
                {shown.items.map((change) => {
                    const number = change.basis?.registrationNumber;
                    return (
                        <TimelineItem
                            key={`${change.changedAt}-${change.basis?.id ?? ""}`}
                            state="done"
                            marker={<Icon icon={change.changedBy ? Pencil : RefreshCw} size="sm" />}
                        >
                            <ul className={styles.fields}>
                                {change.fields.map(({ field, before, after }) => {
                                    const name = t(contractFieldNames[field]);
                                    const was = contractValue(field, before, t);
                                    const now = contractValue(field, after, t);
                                    return (
                                        <li key={field}>
                                            {field === "Notes" || field === "DisagreementNote"
                                                ? t`${name}: змінено`
                                                : `${name}: ${was} → ${now}`}
                                        </li>
                                    );
                                })}
                            </ul>
                            {change.basis && (
                                <Link className={[layout.link, layout.textSm].join(" ")} to={`/documents/${change.basis.id}`}>
                                    {t`На підставі додаткової угоди № ${number}`}
                                </Link>
                            )}
                            <span className={layout.textSm}>{change.changedBy ?? t`Кабінет продовжив договір автоматично`}</span>
                            <time dateTime={change.changedAt} className={[layout.textXs, layout.muted].join(" ")}>
                                {formatDateTime(change.changedAt)}
                            </time>
                        </TimelineItem>
                    );
                })}
            </Timeline>
            <Pager page={shown.page} pageSize={pageSize} totalCount={shown.totalCount} onPage={setPage} />
        </section>
    );
}
