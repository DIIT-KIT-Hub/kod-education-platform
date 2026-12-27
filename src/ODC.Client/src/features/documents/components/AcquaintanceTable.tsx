import { useLingui } from "@lingui/react/macro";
import { Users } from "lucide-react";
import type { AcquaintanceEntryDto } from "@/shared/api/schema";
import { formatDateTime } from "@/shared/i18n/format";
import { momentOf } from "@/shared/lib/sorting";
import { DataGrid, type ListColumn } from "@/shared/ui/DataGrid";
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
    /** The people of the round by the filters. */
    readonly entries: readonly AcquaintanceEntryDto[];
    /** Whether the acknowledgements are signed: the certificates have a column of their own then. */
    readonly signed: boolean;
}

/**
 * The people of a round on the paper: who they are, whether and when they acknowledged the document. The page in sight is
 * what is printed.
 * @param props The props.
 * @returns The table.
 */
export function AcquaintanceTable({ documentId, roundId, entries, signed }: AcquaintanceTableProps) {
    const { t } = useLingui();
    const columns: ListColumn<AcquaintanceEntryDto>[] = [
        {
            key: "person",
            title: t`Працівник`,
            primary: true,
            sortValue: (entry) => entry.person.fullName,
            render: (entry) => <span className={styles.name}>{entry.person.fullName}</span>,
        },
        {
            key: "position",
            title: t`Посада`,
            sortValue: (entry) => entry.position,
            render: (entry) => entry.position ?? "—",
        },
        {
            key: "unit",
            title: t`Підрозділ`,
            sortValue: (entry) => entry.unit,
            render: (entry) => entry.unit ?? "—",
        },
        {
            key: "state",
            title: t`Ознайомлення`,
            sortValue: (entry) => momentOf(entry.acknowledgedAt),
            render: (entry) => (entry.acknowledgedAt ? formatDateTime(entry.acknowledgedAt) : t`Ще не ознайомлено`),
        },
    ];
    if (signed) {
        columns.push({
            key: "certificate",
            title: t`Сертифікат підпису`,
            sortValue: (entry) => entry.certificateSerialNumber && `${entry.certificateIssuer ?? ""} ${entry.certificateSerialNumber}`,
            render: (entry) =>
                entry.certificateSerialNumber ? (
                    <>
                        {entry.certificateIssuer}
                        <a className={styles.serial} href={acquaintanceSignatureUrl(documentId, roundId, entry.id)} download="">
                            {entry.certificateSerialNumber}
                        </a>
                    </>
                ) : (
                    "—"
                ),
        });
    }

    return (
        <div className={styles.sheet}>
            <DataGrid
                columns={columns}
                rows={entries}
                rowKey={(entry) => entry.id}
                caption={t`Працівники`}
                emptyIcon={Users}
                emptyTitle={t`Працівників не знайдено`}
            />
        </div>
    );
}
