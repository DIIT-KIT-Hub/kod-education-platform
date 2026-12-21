import { useLingui } from "@lingui/react/macro";
import { ChevronLeft, ChevronRight } from "lucide-react";
import { formatNumber } from "@/shared/i18n/format";
import { Button } from "./Button";
import styles from "./Pager.module.css";

/**
 * Props of {@link Pager}.
 */
export interface PagerProps {
    /** The 1-based current page. */
    readonly page: number;
    /** The page size. */
    readonly pageSize: number;
    /** The number of items. */
    readonly totalCount: number;
    /** Called with the page to show. */
    readonly onPage: (page: number) => void;
}

/**
 * The pages of a short column beside something else (the signers of a document): which rows are shown and two arrows. It
 * keeps no view state of the page, so it also works in a dialog; a list that is the page itself uses `Pagination`.
 * @param props The props.
 * @returns The pager, or nothing when everything fits on one page.
 */
export function Pager({ page, pageSize, totalCount, onPage }: PagerProps) {
    const { t } = useLingui();
    if (totalCount <= pageSize) {
        return null;
    }

    const firstText = formatNumber((page - 1) * pageSize + 1);
    const lastText = formatNumber(Math.min(page * pageSize, totalCount));
    const totalText = formatNumber(totalCount);
    return (
        <nav className={styles.pager} aria-label={t`Сторінки`}>
            <Button variant="ghost" size="sm" iconOnly icon={ChevronLeft} disabled={page <= 1} onClick={() => onPage(page - 1)}>
                {t`Попередня сторінка`}
            </Button>
            <span className={styles.summary} aria-live="polite">{t`${firstText}–${lastText} з ${totalText}`}</span>
            <Button
                variant="ghost"
                size="sm"
                iconOnly
                icon={ChevronRight}
                disabled={page * pageSize >= totalCount}
                onClick={() => onPage(page + 1)}
            >
                {t`Наступна сторінка`}
            </Button>
        </nav>
    );
}
