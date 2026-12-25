import { useLingui } from "@lingui/react/macro";
import type { AcquaintanceEntryDto } from "@/shared/api/schema";
import { formatDateTime } from "@/shared/i18n/format";
import { acquaintanceSignatureUrl } from "@/features/documents/api/acquaintanceApi";
import styles from "./AcquaintanceTable.module.css";

/**
 * Props of {@link AcquaintanceTable}.
 */
export interface AcquaintanceTableProps {
    /** The document. */
    readonly documentId: string;
    /** The round. */
    readonly roundId: string;
    /** The people on this page of the sheet. */
    readonly entries: readonly AcquaintanceEntryDto[];
    /** Whether the acknowledgements are signed: the certificates have a column of their own then. */
    readonly signed: boolean;
}

/**
 * The people of a round on the paper: who they are, whether and when they acknowledged the document.
 * @param props The props.
 * @returns The table.
 */
export function AcquaintanceTable({ documentId, roundId, entries, signed }: AcquaintanceTableProps) {
    const { t } = useLingui();
    const names = {
        person: t`Працівник`,
        position: t`Посада`,
        unit: t`Підрозділ`,
        state: t`Ознайомлення`,
        certificate: t`Сертифікат підпису`,
    };
    return (
        <table className={styles.table}>
            <thead>
                <tr>
                    <th scope="col">{names.person}</th>
                    <th scope="col">{names.position}</th>
                    <th scope="col">{names.unit}</th>
                    <th scope="col">{names.state}</th>
                    {signed && <th scope="col">{names.certificate}</th>}
                </tr>
            </thead>
            <tbody>
                {entries.map((entry) => (
                    <tr key={entry.id}>
                        <td className={styles.name}>{entry.person.fullName}</td>
                        <td data-label={names.position}>{entry.position ?? "—"}</td>
                        <td data-label={names.unit}>{entry.unit ?? "—"}</td>
                        <td data-label={names.state}>
                            {entry.acknowledgedAt ? formatDateTime(entry.acknowledgedAt) : t`Ще не ознайомлено`}
                        </td>
                        {signed && (
                            <td data-label={names.certificate}>
                                {entry.certificateSerialNumber ? (
                                    <>
                                        {entry.certificateIssuer}
                                        <a
                                            className={styles.serial}
                                            href={acquaintanceSignatureUrl(documentId, roundId, entry.id)}
                                            download=""
                                        >
                                            {entry.certificateSerialNumber}
                                        </a>
                                    </>
                                ) : (
                                    "—"
                                )}
                            </td>
                        )}
                    </tr>
                ))}
            </tbody>
        </table>
    );
}
