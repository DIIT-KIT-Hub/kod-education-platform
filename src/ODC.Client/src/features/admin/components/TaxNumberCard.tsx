import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { FileSignature } from "lucide-react";
import { useState } from "react";
import { apiUrl } from "@/shared/api/organization";
import type { UserDetailsDto } from "@/shared/api/schema";
import { formatDateTime } from "@/shared/i18n/format";
import { downloadFile } from "@/shared/lib/download";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { OrganizationLink } from "@/shared/ui/OrganizationLink";
import { taxNumberEvidenceQuery } from "@/features/admin/api/adminApi";
import { DownloadButton } from "./DownloadButton";
import { PagedItems } from "@/shared/ui/PagedItems";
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
 * The signed statements of an account, read when this part of the card appears (the administrator asked for them) and
 * forgotten when it goes.
 * @param props The props.
 * @param props.userId The account.
 * @returns The statements.
 */
function SignedStatements({ userId }: { readonly userId: string }) {
    const { t } = useLingui();
    const evidence = useQuery(taxNumberEvidenceQuery(userId));

    return (
        <>
            {evidence.isError && <ReadStatementsButton busy={evidence.isFetching} onClick={() => void evidence.refetch()} />}
            {evidence.data?.length === 0 && <p className={layout.muted}>{t`Підписаних заяв немає.`}</p>}
            <PagedItems bare items={evidence.data ?? []}>
                {(shown) =>
                    shown.map((item) => (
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
                                    download={(fileName) =>
                                        downloadFile(apiUrl(`/api/v1/signing/tax-number-evidence/${userId}/${item.id}/signature`), fileName)
                                    }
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
                    ))
                }
            </PagedItems>
        </>
    );
}

/**
 * The button that asks for the signed statements.
 * @param props The props.
 * @param props.busy Whether they are being read.
 * @param props.onClick Reads them.
 * @returns The button.
 */
function ReadStatementsButton({ busy = false, onClick }: { readonly busy?: boolean; readonly onClick: () => void }) {
    const { t } = useLingui();
    return (
        <div>
            <Button variant="secondary" size="sm" icon={FileSignature} busy={busy} onClick={onClick}>
                {t`Показати підписані заяви`}
            </Button>
        </div>
    );
}

/**
 * The taxpayer number's binding on the user card: whether and when the owner bound it by signing the cabinet's
 * statement (review R2-W03); for a platform administrator also the other accounts holding the number and the signed
 * statements themselves, read only on request and audited (review R2-V03). The statements shown are those of the binding
 * on the card: once it changes (the number, its confirmation), they go and the administrator asks for the current ones
 * (review R6-Z08).
 * @param props The props.
 * @returns The card.
 */
export function TaxNumberCard({ user }: TaxNumberCardProps) {
    const { t } = useLingui();
    const binding = [user.id, user.taxNumber, user.taxNumberConfirmed, user.taxNumberConfirmedAt].join(" ");
    const [asked, setAsked] = useState<string | null>(null);
    const holders = user.taxNumberHolders;

    return (
        <Card
            title={t`Підтвердження РНОКПП`}
            subtitle={t`Власник підписує своїм ключем заяву про РНОКПП, і кабінет пов'язує номер з обліковим записом. До цього його підписи не приймаються.`}
        >
            <div className={layout.stack}>
                {user.taxNumberConfirmed !== null && (
                    <DescriptionList
                        items={[
                            [
                                t`Статус`,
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
                            <PagedItems bare items={holders}>
                                {(shown) => (
                                    <ul className={styles.holders}>
                                        {shown.map((holder) => (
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
                            </PagedItems>
                        )}
                    </div>
                )}
                {user.canReadTaxNumberEvidence &&
                    (asked === binding ? (
                        <SignedStatements userId={user.id} />
                    ) : (
                        <ReadStatementsButton onClick={() => setAsked(binding)} />
                    ))}
            </div>
        </Card>
    );
}
