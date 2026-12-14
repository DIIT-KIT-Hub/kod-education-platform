import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { FileSignature } from "lucide-react";
import { useState } from "react";
import { apiUrl } from "@/shared/api/organization";
import { describeError } from "@/shared/api/problem";
import type { UserDetailsDto } from "@/shared/api/schema";
import { formatDateTime } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { OrganizationLink } from "@/shared/ui/OrganizationLink";
import { taxNumberEvidenceQuery } from "@/features/admin/api/adminApi";
import { DownloadButton } from "./DownloadButton";
import styles from "./TaxNumberCard.module.css";

/**
 * Props of {@link TaxNumberCard}.
 */
export interface TaxNumberCardProps {
    /** The account of the card. */
    readonly user: UserDetailsDto;
}

/**
 * Whether the card has anything to show about the taxpayer number: the number is shown to the reader (its
 * confirmation then too, review R2-W03), or the reader is a platform administrator (the other holders, the evidence).
 * @param user The account.
 * @returns Whether to show the card.
 */
export function hasTaxNumberCard(user: UserDetailsDto): boolean {
    return user.taxNumberConfirmed !== null || user.taxNumberHolders !== null;
}

/**
 * The taxpayer number's binding on the user card: whether and when the owner bound it by signing the cabinet's
 * statement (review R2-W03); for a platform administrator also the other accounts holding the number and the signed
 * statements themselves, read only on request and audited (review R2-V03).
 * @param props The props.
 * @returns The card.
 */
export function TaxNumberCard({ user }: TaxNumberCardProps) {
    const { t } = useLingui();
    const [reading, setReading] = useState(false);
    const evidence = useQuery({ ...taxNumberEvidenceQuery(user.id), enabled: reading && user.canReadTaxNumberEvidence });
    const holders = user.taxNumberHolders;

    return (
        <Card
            title={t`Підтвердження РНОКПП`}
            subtitle={t`Власник прив'язує РНОКПП до облікового запису, підписавши своїм ключем заяву кабінету; лише тоді його підписи приймаються.`}
        >
            <div className={layout.stack}>
                {user.taxNumberConfirmed !== null && (
                    <DescriptionList
                        items={[
                            [
                                t`Стан`,
                                user.taxNumberConfirmed && user.taxNumberConfirmedAt
                                    ? t`Підтверджено підписом власника ${formatDateTime(user.taxNumberConfirmedAt)}`
                                    : t`Не підтверджено: власник ще не підписав заяву`,
                            ],
                        ]}
                    />
                )}
                {holders !== null && (
                    <div className={layout.stackSm}>
                        <h3 className={styles.heading}>{t`Інші облікові записи з цим РНОКПП`}</h3>
                        {holders.length === 0 ? (
                            <p className={layout.muted}>{t`Немає.`}</p>
                        ) : (
                            <ul className={styles.holders}>
                                {holders.map((holder) => (
                                    <li key={holder.id} className={layout.stackSm}>
                                        <OrganizationLink
                                            organizationCode={holder.organizationCode}
                                            to={`/admin/users/${holder.id}`}
                                            className={layout.strong}
                                        >
                                            {holder.fullName}
                                        </OrganizationLink>
                                        <span className={[layout.textSm, layout.muted].join(" ")}>
                                            {holder.email} ·{" "}
                                            {holder.confirmedAt
                                                ? t`підтверджено ${formatDateTime(holder.confirmedAt)}`
                                                : t`не підтверджено`}
                                        </span>
                                    </li>
                                ))}
                            </ul>
                        )}
                    </div>
                )}
                {user.canReadTaxNumberEvidence && !reading && (
                    <div>
                        <Button variant="secondary" size="sm" icon={FileSignature} onClick={() => setReading(true)}>
                            {t`Показати підписані заяви`}
                        </Button>
                    </div>
                )}
                {reading && evidence.isError && (
                    <Alert tone="danger">{describeError(evidence.error, t`Не вдалося прочитати підписані заяви.`)}</Alert>
                )}
                {reading && evidence.data?.length === 0 && <p className={layout.muted}>{t`Підписаних заяв немає.`}</p>}
                {evidence.data?.map((item) => (
                    <div key={item.id} className={layout.stackSm}>
                        <DescriptionList
                            items={[
                                [t`Підписано`, formatDateTime(item.confirmedAt)],
                                [t`Видавець сертифіката`, item.certificateIssuer],
                                [t`Серійний номер сертифіката`, item.certificateSerialNumber],
                            ]}
                        />
                        <pre className={styles.statement}>{item.statement}</pre>
                        <div>
                            <DownloadButton
                                href={apiUrl(`/api/v1/signing/tax-number-evidence/${user.id}/${item.id}/signature`)}
                                fileName="tax-number-statement.p7s"
                                variant="secondary"
                                size="sm"
                                messages={{
                                    started: t`Завантажуємо підпис заяви…`,
                                    done: (name) => t`Підпис заяви збережено: ${name}`,
                                    failed: t`Не вдалося завантажити підпис заяви.`,
                                }}
                            >
                                {t`Завантажити підпис (.p7s)`}
                            </DownloadButton>
                        </div>
                    </div>
                ))}
            </div>
        </Card>
    );
}
