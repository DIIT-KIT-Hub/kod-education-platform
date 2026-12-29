import { msg } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { FileDiff } from "lucide-react";
import { useId, useState } from "react";
import type { AuditChangeDto, AuditEntryDto } from "@/shared/api/schema";
import { auditFieldName } from "@/shared/i18n/auditNames";
import { formatExactMoment } from "@/shared/i18n/format";
import { useGridState } from "@/shared/lib/gridView";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid, type ListColumn } from "@/shared/ui/DataGrid";
import { PersonName } from "@/shared/ui/PersonName";
import layout from "@/shared/styles/layout.module.css";
import { PagedItems } from "@/shared/ui/PagedItems";
import { auditEntityName } from "@/features/admin/lib/auditEvents";
import styles from "./AuditChanges.module.css";

/**
 * The names of the states of a recorded change.
 */
const stateNames = {
    Added: msg({ message: "Додано", context: "audit" }),
    Modified: msg({ message: "Змінено", context: "audit" }),
    Deleted: msg({ message: "Видалено", context: "audit" }),
};

/**
 * The hidden mark of a changed property (read by screen readers; the row's colour shows it to the eye).
 */
const changedMark = msg({ message: "змінено", context: "audit" });

/**
 * How many properties of one entity stand on a page of its table: nearly every entity fits whole.
 */
const fieldsOnPage = 25;

/**
 * What an action changed: every entity before and after. An entry without a record says so.
 * @param props The props.
 * @param props.entry The audit entry whose record is shown.
 * @returns The section of the page.
 */
export function AuditChanges({ entry }: { readonly entry: AuditEntryDto }) {
    const { t } = useLingui();
    const heading = useId();
    const { changes } = entry;

    return (
        <section className={styles.changes} aria-labelledby={heading}>
            <h2 id={heading} className={styles.heading}>
                {t`Зміни`}
                {changes.length > 0 && <span className={layout.muted}> ({changes.length})</span>}
            </h2>
            {changes.length === 0 ? (
                <p className={styles.note}>{t`Подія нічого не змінила в даних кабінету.`}</p>
            ) : (
                <PagedItems bare items={changes}>
                    {(shown) =>
                        shown.map((change) => (
                            <Change key={`${change.entity}/${change.key ?? ""}/${String(changes.indexOf(change))}`} change={change} />
                        ))
                    }
                </PagedItems>
            )}
        </section>
    );
}

/**
 * A recorded change with the word of its state.
 */
type StatedChange = AuditChangeDto & { readonly state: keyof typeof stateNames };

/**
 * Whether a change is one of an entity, not the mark of a record cut short.
 * @param change The change.
 * @returns True for a change of an entity.
 */
function isStated(change: AuditChangeDto): change is StatedChange {
    return change.state !== "Truncated";
}

/**
 * One entity's change, or the note that the rest was not recorded.
 * @param props The props.
 * @param props.change The change.
 * @returns The table or the note.
 */
function Change({ change }: { readonly change: AuditChangeDto }) {
    const { t } = useLingui();
    return isStated(change) ? (
        <ChangeTable change={change} />
    ) : (
        <p className={styles.note}>{t`Решту змін не записано: запис завеликий.`}</p>
    );
}

/**
 * One entity's change: its name and state, the person whose data it is (their photo, name and place of work) or else its
 * key, then a row per property with the value before and after. Of a changed entity only the changed properties stand
 * there until the reader asks for the others, which then follow them (the changed ones first and marked, until a column
 * sorts them).
 * @param props The props.
 * @param props.change The change.
 * @returns The table.
 */
function ChangeTable({ change }: { readonly change: StatedChange }) {
    const { t } = useLingui();
    const grid = useGridState(fieldsOnPage);
    const [whole, setWhole] = useState(false);
    const entityName = auditEntityName(change.entity, t);
    const fieldName = (name: string) => auditFieldName(name, t);
    const changed = new Set(change.changed ?? []);
    const names = [...new Set([...Object.keys(change.before ?? {}), ...Object.keys(change.after ?? {})])].sort((a, b) => {
        // The changed properties first, then the rest in the order of their names.
        const order = Number(changed.has(b)) - Number(changed.has(a));
        return order === 0 ? fieldName(a).localeCompare(fieldName(b)) : order;
    });
    const unchanged = changed.size === 0 ? 0 : names.filter((name) => !changed.has(name)).length;

    const columns: ListColumn<string>[] = [
        {
            key: "field",
            title: t`Поле`,
            sortValue: fieldName,
            primary: true,
            render: (name) =>
                changed.has(name) ? (
                    // The style of the whole row reads the mark.
                    <span data-changed="">
                        {fieldName(name)}
                        <span className={layout.visuallyHidden}> ({t(changedMark)})</span>
                    </span>
                ) : (
                    fieldName(name)
                ),
        },
        {
            key: "before",
            title: t`Було`,
            sortValue: (name) => change.before?.[name],
            width: 28,
            render: (name) => (change.before ? <Value value={change.before[name]} /> : "—"),
        },
        {
            key: "after",
            title: t`Стало`,
            sortValue: (name) => change.after?.[name],
            width: 28,
            render: (name) => (change.after ? <Value value={change.after[name]} /> : "—"),
        },
    ];

    return (
        <section className={styles.change} aria-label={`${entityName} ${change.person?.fullName ?? change.key ?? ""}`.trim()}>
            <header className={styles.title}>
                <h3 className={styles.entity}>{entityName}</h3>
                <Badge tone={change.state === "Deleted" ? "danger" : change.state === "Added" ? "inverse" : "outline"}>
                    {t(stateNames[change.state])}
                </Badge>
                {change.key && !change.person && <code className={styles.key}>{change.key}</code>}
                {unchanged > 0 && (
                    <span className={styles.toggle}>
                        <Button
                            variant="ghost"
                            aria-expanded={whole}
                            onClick={() => {
                                setWhole(!whole);
                                grid.change({ ...grid.view, page: 1 });
                            }}
                        >
                            {whole ? t`Лише змінені поля` : t`Показати всі поля (+${unchanged})`}
                        </Button>
                    </span>
                )}
            </header>
            {change.person && <PersonName name={change.person.fullName} photoId={change.person.photoId} meta={change.person.workplace} />}
            <DataGrid
                columns={columns}
                rows={whole || unchanged === 0 ? names : names.filter((name) => changed.has(name))}
                state={grid}
                rowKey={(name) => name}
                caption={entityName}
                emptyIcon={FileDiff}
                emptyTitle={t`Нічого не змінено`}
            />
        </section>
    );
}

/**
 * How the server writes a moment into a record.
 */
const recordedMoment = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d+)?(?:Z|[+-]\d{2}:\d{2})$/;

/**
 * A recorded value: empty values are marked, so a value that became empty is visible, and a moment is written in Kyiv time.
 * @param props The props.
 * @param props.value The value.
 * @returns The value.
 */
function Value({ value }: { readonly value: string | null | undefined }) {
    if (value === null || value === undefined) {
        return <span className={styles.empty}>null</span>;
    }

    return recordedMoment.test(value) ? formatExactMoment(value) : value;
}
