import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { CircleCheck, CircleDashed, SearchX } from "lucide-react";
import { Link } from "react-router";
import type { ContractCheckDto, RequisiteCheckDto } from "@/shared/api/schema";
import { formatMoney } from "@/shared/contracts/contractTerms";
import { numberLabel } from "@/shared/i18n/display";
import layout from "@/shared/styles/layout.module.css";
import { Card } from "@/shared/ui/Card";
import { Icon } from "@/shared/ui/Icon";
import { documentChecksQuery } from "@/features/documents/api/captureApi";
import { contractPartyTexts, requisiteNames, requisiteOutcomeNames, uncomparedAmountTexts } from "@/features/documents/lib/capture";
import styles from "./DocumentChecks.module.css";
import { PagedItems } from "@/shared/ui/PagedItems";

/** The icon of each outcome, beside its words. */
const icons = { Found: CircleCheck, NotFoundInText: SearchX, NotChecked: CircleDashed } as const;

/**
 * What the cabinet could compare of a document: the requisites in the text of its file, the amount against its contract and
 * documents that may be the same one. It judges nothing and stops nothing. Only the author and whoever manages the document
 * get it; for anyone else, and when there is nothing to tell, nothing is shown.
 * @param props The document.
 * @returns The card, or nothing.
 */
export function DocumentChecks({ documentId }: { readonly documentId: string }) {
    const { t } = useLingui();
    const checks = useQuery(documentChecksQuery(documentId)).data;
    if (!checks || checks.requisites.length + checks.contracts.length + checks.duplicates.length === 0) {
        return null;
    }

    return (
        <Card
            title={t({ message: "Перевірка", context: "document-checks" })}
            subtitle={t`Кабінет шукав ці дані в тексті файлу. Він не оцінює, чи документ правильний.`}
        >
            {checks.requisites.length > 0 && (
                <PagedItems items={checks.requisites}>
                    {(shown) => (
                        <ul className={styles.requisites} aria-label={t`Реквізити в тексті файлу`}>
                            {shown.map((item) => (
                                <RequisiteRow key={item.requisite} item={item} />
                            ))}
                        </ul>
                    )}
                </PagedItems>
            )}
            {checks.contracts.length > 0 && (
                <section className={styles.section}>
                    <h3 className={styles.heading}>{t`Порівняння з договором`}</h3>
                    <PagedItems items={checks.contracts}>
                        {(shown) => (
                            <ul className={styles.rows}>
                                {shown.map((contract) => (
                                    <ContractRow key={contract.contractId} contract={contract} />
                                ))}
                            </ul>
                        )}
                    </PagedItems>
                </section>
            )}
            {checks.duplicates.length > 0 && (
                <section className={styles.section}>
                    <h3 className={styles.heading}>{t`Можливо, такий документ уже є`}</h3>
                    <PagedItems items={checks.duplicates}>
                        {(shown) => (
                            <ul className={styles.rows}>
                                {shown.map((item) => (
                                    <li key={item.documentId} className={styles.row}>
                                        <DocumentReference id={item.documentId} number={item.number} title={item.title} />
                                        <span className={styles.text}>
                                            {item.isSame
                                                ? t`Той самий контрагент і номер; дата й сума не відрізняються, наскільки їх вказано.`
                                                : t`Той самий контрагент і номер, але інша дата або сума.`}
                                        </span>
                                    </li>
                                ))}
                            </ul>
                        )}
                    </PagedItems>
                </section>
            )}
        </Card>
    );
}

/**
 * A requisite with what came of looking for it.
 * @param props The requisite.
 * @returns The row.
 */
function RequisiteRow({ item }: { readonly item: RequisiteCheckDto }) {
    const { t } = useLingui();
    return (
        <li className={styles.requisite}>
            <Icon icon={icons[item.outcome]} size="sm" />
            <span className={styles.name}>{t(requisiteNames[item.requisite])}</span>
            <span className={styles.outcome}>{t(requisiteOutcomeNames[item.outcome])}</span>
        </li>
    );
}

/**
 * The comparison with a contract, in plain words.
 * @param props The comparison.
 * @returns The row.
 */
function ContractRow({ contract }: { readonly contract: ContractCheckDto }) {
    const { t } = useLingui();
    const total = formatMoney(contract.total ?? 0, contract.currency);
    const limit = formatMoney(contract.contractAmount ?? 0, contract.currency);

    /**
     * What the comparison of the amounts came to.
     * @returns The sentence.
     */
    function amounts(): string {
        switch (contract.amount) {
            case "Within":
                return t`За документами, доступними Вам, разом ${total}: це в межах суми договору ${limit}.`;
            case "Exceeds":
                return t`За документами, доступними Вам, разом ${total}: це більше за суму договору ${limit}.`;
            default:
                return t(uncomparedAmountTexts[contract.amount]);
        }
    }

    return (
        <li className={styles.row}>
            <DocumentReference id={contract.contractId} number={contract.number} title={contract.title} />
            <span className={styles.text}>{amounts()}</span>
            {contract.counterparty !== "Unknown" && <span className={styles.text}>{t(contractPartyTexts[contract.counterparty])}</span>}
        </li>
    );
}

/**
 * Props of {@link DocumentReference}.
 */
interface DocumentReferenceProps {
    /** The document. */
    readonly id: string;
    /** Its number, or null before the registration. */
    readonly number: string | null;
    /** Its title. */
    readonly title: string;
}

/**
 * A link to another document.
 * @param props The document.
 * @returns The link.
 */
function DocumentReference({ id, number, title }: DocumentReferenceProps) {
    const { t } = useLingui();
    return (
        <Link className={layout.link} to={`/documents/${id}`}>
            {t(numberLabel(number))} · {title}
        </Link>
    );
}
