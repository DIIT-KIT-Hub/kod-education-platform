import { msg } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { FileDiff } from "lucide-react";
import { useState } from "react";
import type { AuditChangeDto, AuditEntryDto } from "@/shared/api/schema";
import { auditEntityNames, auditFieldName } from "@/shared/i18n/auditNames";
import { useGridState } from "@/shared/lib/gridView";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid, type ListColumn } from "@/shared/ui/DataGrid";
import { Dialog } from "@/shared/ui/Dialog";
import { PersonName } from "@/shared/ui/PersonName";
import layout from "@/shared/styles/layout.module.css";
import { PagedItems } from "@/shared/ui/PagedItems";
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
 * Props of {@link AuditChanges}.
 */
interface AuditChangesProps {
    /** The audit entry whose record is shown. */
    readonly entry: AuditEntryDto;
    /** The name of the event, for the dialog's title. */
    readonly eventName: string;
}

/**
 * The button of an audit entry that opens what the action changed: every entity before and after, the changed
 * properties marked. Nothing when the entry has no record.
 * @param props The props.
 * @returns The button with its dialog, or nothing.
 */
export function AuditChanges({ entry, eventName }: AuditChangesProps) {
    const { t } = useLingui();
    const [open, setOpen] = useState(false);
    const changes = entry.changes;
    if (changes.length === 0) {
        return null;
    }

    return (
        <>
            <span className={styles.open}>
                <Button variant="ghost" size="sm" icon={FileDiff} onClick={() => setOpen(true)}>
                    {t`Зміни`} ({changes.length})
                </Button>
            </span>
            {/* The dialog stands in a cell of the log: its texts wrap although the cell is one line. */}
            <span className={styles.wrapping}>
                <Dialog open={open} onClose={() => setOpen(false)} title={t`Зміни: ${eventName}`} wide>
                    {/* Every row of the log has such a dialog: its tables are built only when it opens. */}
                    {open && (
                        <div className={styles.changes}>
                            {entry.action === "data.changed" && entry.details && (
                                <p className={styles.note}>{t`Команда сервера: ${entry.details}`}</p>
                            )}
                            <PagedItems bare items={changes}>
                                {(shown) =>
                                    shown.map((change) => (
                                        <Change
                                            key={`${change.entity}/${change.key ?? ""}/${String(changes.indexOf(change))}`}
                                            change={change}
                                        />
                                    ))
                                }
                            </PagedItems>
                        </div>
                    )}
                </Dialog>
            </span>
        </>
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
 * key, then a row per property with the value before and after: the changed ones first and marked, until a column sorts them.
 * @param props The props.
 * @param props.change The change.
 * @returns The table.
 */
function ChangeTable({ change }: { readonly change: StatedChange }) {
    const { t } = useLingui();
    const grid = useGridState();
    const entity = Object.hasOwn(auditEntityNames, change.entity) ? auditEntityNames[change.entity] : undefined;
    const entityName = entity ? t(entity) : change.entity;
    const fieldName = (name: string) => auditFieldName(name, t);
    const changed = new Set(change.changed ?? []);
    const names = [...new Set([...Object.keys(change.before ?? {}), ...Object.keys(change.after ?? {})])].sort((a, b) => {
        // The changed properties first, then the rest in the order of their names.
        const order = Number(changed.has(b)) - Number(changed.has(a));
        return order === 0 ? fieldName(a).localeCompare(fieldName(b)) : order;
    });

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
                <strong>{entityName}</strong>
                {change.key && !change.person && <code className={styles.key}>{change.key}</code>}
                <Badge tone={change.state === "Deleted" ? "danger" : change.state === "Added" ? "inverse" : "outline"}>
                    {t(stateNames[change.state])}
                </Badge>
            </header>
            {change.person && <PersonName name={change.person.fullName} photoId={change.person.photoId} meta={change.person.workplace} />}
            <DataGrid
                columns={columns}
                rows={names}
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
 * A recorded value: empty values are marked, so a value that became empty is visible.
 * @param props The props.
 * @param props.value The value.
 * @returns The value.
 */
function Value({ value }: { readonly value: string | null | undefined }) {
    return value ?? <span className={styles.empty}>null</span>;
}
