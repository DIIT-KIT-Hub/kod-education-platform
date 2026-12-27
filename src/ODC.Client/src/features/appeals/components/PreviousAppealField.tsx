import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { X } from "lucide-react";
import { useRef, useState } from "react";
import type { AppealListItemDto, AppealRefDto } from "@/shared/api/schema";
import { formatDay } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Field } from "@/shared/ui/Field";
import { Pager } from "@/shared/ui/Pager";
import { SearchInput } from "@/shared/ui/SearchInput";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { appealListQuery } from "@/features/appeals/api/appealsApi";
import styles from "./appeals.module.css";

/** The shortest text the appeals are looked for by. */
const minTermLength = 2;

/** How many found appeals are shown at once. */
const pageSize = 10;

/** An earlier appeal: its index and, once found by the search, what tells it from the others. */
export type PreviousAppeal = Pick<AppealRefDto, "id" | "index"> & Partial<Pick<AppealListItemDto, "registeredOn" | "subject">>;

/**
 * Props of {@link PreviousAppealField}.
 */
export interface PreviousAppealFieldProps {
    /** The chosen appeal. */
    readonly appeal: PreviousAppeal | null;
    /** Called with the chosen appeal, or null when the choice is taken back. */
    readonly onAppeal: (appeal: PreviousAppeal | null) => void;
    /** What the choice is for. */
    readonly hint: string;
    /** Offers only the closed appeals. */
    readonly closedOnly?: boolean;
    /** The appeal that is being decided on: it is never offered. */
    readonly exceptId?: string;
    /** Whether one must be chosen. */
    readonly required?: boolean;
    /** What is wrong with the choice. */
    readonly error?: string | undefined;
}

/**
 * An earlier appeal, found in the register by a part of its index, subject or applicant's name.
 * @param props The props.
 * @returns The field.
 */
export function PreviousAppealField({ appeal, onAppeal, hint, closedOnly, exceptId, required, error }: PreviousAppealFieldProps) {
    const { t } = useLingui();
    const place = useRef<HTMLDivElement>(null);
    const [term, setTerm] = useState("");
    const [page, setPage] = useState(1);
    const searching = appeal === null && term.length >= minTermLength;
    const filters = { view: "All", state: closedOnly ? "Closed" : undefined, search: term } as const;
    const found = useQuery({ ...appealListQuery(filters, page, pageSize), enabled: searching });
    const appeals = (found.data?.items ?? []).filter((item) => item.id !== exceptId);

    /**
     * Takes an appeal, or none to look for another. The pressed button goes away with it, so the keyboard moves to what
     * stands in its place.
     * @param next The appeal, or null.
     */
    function choose(next: PreviousAppeal | null): void {
        onAppeal(next);
        requestAnimationFrame(() => place.current?.querySelector<HTMLElement>("input, button")?.focus());
    }

    return (
        <div ref={place} className={layout.stackSm}>
            {appeal ? (
                <>
                    <span className={layout.strong}>{t`Попереднє звернення`}</span>
                    <div className={styles.document}>
                        <FoundAppeal appeal={appeal} />
                        <Button variant="ghost" size="sm" iconOnly icon={X} onClick={() => choose(null)}>
                            {t`Обрати інше звернення`}
                        </Button>
                    </div>
                </>
            ) : (
                <Field label={t`Попереднє звернення`} hint={hint} required={required} error={error}>
                    {(ids) => (
                        <SearchInput
                            {...ids}
                            labelled
                            value={term}
                            placeholder={t`Індекс, зміст або ім'я`}
                            onSearch={(value) => {
                                setTerm(value);
                                setPage(1);
                            }}
                        />
                    )}
                </Field>
            )}
            {searching && found.isPending && <SkeletonList rows={3} media="none" />}
            {searching && found.data && appeals.length === 0 && (
                <p className={layout.muted} role="status">
                    {t`Звернень не знайдено`}
                </p>
            )}
            {searching && appeals.length > 0 && (
                <ul className={styles.results} aria-label={t`Знайдені звернення`}>
                    {appeals.map((item) => (
                        <li key={item.id}>
                            <button type="button" onClick={() => choose(item)}>
                                <FoundAppeal appeal={item} />
                            </button>
                        </li>
                    ))}
                </ul>
            )}
            {searching && found.data && <Pager page={page} pageSize={pageSize} totalCount={found.data.totalCount} onPage={setPage} />}
        </div>
    );
}

/**
 * An appeal in the search: its index, day and subject.
 * @param props The appeal.
 * @returns The lines.
 */
function FoundAppeal({ appeal }: { readonly appeal: PreviousAppeal }) {
    const day = appeal.registeredOn ? formatDay(appeal.registeredOn) : null;
    return (
        <span className={styles.documentText}>
            <span className={layout.strong}>{[appeal.index, day].filter(Boolean).join(" · ")}</span>
            {appeal.subject && <span className={[layout.textSm, layout.muted].join(" ")}>{appeal.subject}</span>}
        </span>
    );
}
