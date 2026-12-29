import { useLingui } from "@lingui/react/macro";
import { SlidersHorizontal, X } from "lucide-react";
import { Children, Fragment, useId, useState, type ReactNode } from "react";
import { formatNumber } from "@/shared/i18n/format";
import { useMediaQuery } from "@/shared/lib/useMediaQuery";
import { Button } from "./Button";
import { Dialog } from "./Dialog";
import styles from "./FilterBar.module.css";

/**
 * A filter that is on, as the row of applied filters shows it.
 */
export interface AppliedFilter {
    /** A key that tells it from the others. */
    readonly key: string;
    /** What it narrows the list to: the name of the filter and the value («Статус: чинні»). */
    readonly label: string;
    /** Takes the filter off. */
    readonly onRemove: () => void;
}

/**
 * Props of {@link FilterBar}.
 */
export interface FilterBarProps {
    /** The search field: a `SearchInput`. */
    readonly search?: ReactNode;
    /** The filters people change most, at most three: selects as wide as their choice (`fit`) and toggles that stand in the row. */
    readonly quick?: ReactNode;
    /** What the list offers beside filtering — the export, the way it is shown —, at the far end of the row. */
    readonly actions?: ReactNode;
    /** The further filters, in groups ({@link FilterGroup}); with them the row gets the «Фільтри» button. */
    readonly children?: ReactNode;
    /**
     * The further filters that are on — those of the panel, whose controls are out of sight while it is closed: each
     * becomes a chip that takes it off, and the button of the panel counts them. A quick filter and the search show
     * their value themselves and get no chip.
     */
    readonly applied?: readonly AppliedFilter[];
    /** Whether anything narrows the list, the search and the quick filters too: then the row of the result is shown. */
    readonly filtered?: boolean;
    /** Takes off every filter and the search. */
    readonly onReset?: () => void;
    /** How many rows the list found: shown while something narrows it, and on the button of the panel on a phone. */
    readonly found?: number | undefined;
}

/**
 * The toolbar of a list (docs/UI-FILTERS-AND-SPACING.md, "Фільтри"): the search, the few filters people change most,
 * the «Фільтри» button with the further ones in named groups, and what the list offers beside filtering at the far
 * end. Under it stand the filters that are on, each a chip that takes it off, and «Скинути все». Every control of the
 * row has one height. A filter works as soon as it is changed: the list is the answer, the address keeps the state. On
 * a wide screen the further filters unfold under the row and move the list down with them; on
 * a phone they open as a sheet over the page, whose button tells how many rows there are.
 * @param props The props.
 * @returns The toolbar.
 */
export function FilterBar({ search, quick, actions, children, applied = [], filtered, onReset, found }: FilterBarProps) {
    const { t } = useLingui();
    const panel = useId();
    const [open, setOpen] = useState(false);
    // The fields are made when the panel is first opened and stay afterwards: a search typed there right before the
    // panel is closed still reports its text after its pause.
    const [opened, setOpened] = useState(false);
    const narrow = useMediaQuery("(max-width: 767.98px)");
    const inPanel = applied.length;
    const narrowed = filtered ?? applied.length > 0;
    const rows = found === undefined ? undefined : formatNumber(found);

    return (
        <div className={styles.bar} role="search" aria-label={t`Пошук і фільтри`}>
            <div className={styles.row}>
                {search}
                {quick}
                {children !== undefined && (
                    <Button
                        variant="secondary"
                        icon={SlidersHorizontal}
                        aria-expanded={open}
                        aria-controls={narrow ? undefined : panel}
                        aria-haspopup={narrow ? "dialog" : undefined}
                        onClick={() => {
                            setOpen(!open);
                            setOpened(true);
                        }}
                    >
                        {inPanel > 0 ? t`Фільтри (${inPanel})` : t`Фільтри`}
                    </Button>
                )}
                {actions !== undefined && <div className={styles.actions}>{actions}</div>}
            </div>

            {children !== undefined && !narrow && (
                // Folded, it is out of reach of the keyboard and of screen readers, and its fields keep what was typed.
                <div id={panel} className={styles.fold} data-open={open || undefined} inert={!open} aria-hidden={!open || undefined}>
                    <div className={styles.foldInner}>{opened && <div className={styles.panel}>{children}</div>}</div>
                </div>
            )}
            {children !== undefined && narrow && (
                <Dialog
                    open={open}
                    onClose={() => setOpen(false)}
                    title={t`Фільтри`}
                    actions={
                        <>
                            {onReset && (
                                <Button variant="ghost" disabled={!narrowed} onClick={onReset}>
                                    {t`Скинути все`}
                                </Button>
                            )}
                            <Button onClick={() => setOpen(false)}>{rows === undefined ? t`Показати` : t`Показати (${rows})`}</Button>
                        </>
                    }
                >
                    {opened && <div className={styles.sheet}>{children}</div>}
                </Dialog>
            )}

            {narrowed && (
                <div className={styles.applied}>
                    {rows !== undefined && (
                        <p className={styles.found} role="status">
                            {t`Знайдено: ${rows}`}
                        </p>
                    )}
                    {applied.length > 0 && (
                        <ul className={styles.chips} aria-label={t`Увімкнені фільтри`}>
                            {applied.map(({ key, label, onRemove }) => (
                                <li key={key}>
                                    <button
                                        type="button"
                                        className={styles.chip}
                                        aria-label={t`Прибрати фільтр: ${label}`}
                                        onClick={onRemove}
                                    >
                                        <span>{label}</span>
                                        <X aria-hidden="true" />
                                    </button>
                                </li>
                            ))}
                        </ul>
                    )}
                    {onReset && (
                        <Button variant="ghost" onClick={onReset}>
                            {t`Скинути все`}
                        </Button>
                    )}
                </div>
            )}
        </div>
    );
}

/**
 * Props of {@link FilterGroup}.
 */
export interface FilterGroupProps {
    /** What the filters of the group are about, a noun or two: «Дати», «Люди й підрозділи». */
    readonly title: string;
    /** The fields: each a `Field` with a visible label. */
    readonly children: ReactNode;
}

/**
 * A named group of the further filters of a {@link FilterBar}.
 * @param props The props.
 * @returns The group.
 */
export function FilterGroup({ title, children }: FilterGroupProps) {
    return (
        <fieldset className={styles.group}>
            <legend className={styles.groupTitle}>{title}</legend>
            <div className={styles.fields}>{children}</div>
        </fieldset>
    );
}

/**
 * Props of {@link FilterRange}.
 */
export interface FilterRangeProps {
    /** What the range is of: «Створено», «Діє до». */
    readonly label: string;
    /** The two date fields, the earlier one first: `DatePicker`s named by `aria-label` («Створено від», «Створено до»). */
    readonly children: ReactNode;
}

/**
 * A range of dates among the filters: one name, two fields side by side with a dash between them. Where the two do not
 * fit (a phone, a narrow column of the panel) they stand one under the other, each after its word, «від» and «до»: a
 * dash at the end of the first line would say nothing. The words are for the eye; the fields carry their own names.
 * @param props The props.
 * @returns The range.
 */
export function FilterRange({ label, children }: FilterRangeProps) {
    const { t } = useLingui();
    const edges = [t({ message: "від", context: "range" }), t({ message: "до", context: "range" })];
    return (
        <fieldset className={styles.range}>
            <legend className={styles.rangeLabel}>{label}</legend>
            <div className={styles.rangeRoom}>
                <div className={styles.rangeFields}>
                    {Children.toArray(children).map((field, index) => (
                        <Fragment key={index}>
                            {index > 0 && (
                                <span className={styles.rangeDash} aria-hidden="true">
                                    –
                                </span>
                            )}
                            <span className={styles.rangeEdge} aria-hidden="true">
                                {edges[index]}
                            </span>
                            {field}
                        </Fragment>
                    ))}
                </div>
            </div>
        </fieldset>
    );
}
