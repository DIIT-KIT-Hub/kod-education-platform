import { useLingui } from "@lingui/react/macro";
import type { DocumentListItemDto } from "@/shared/api/schema";
import { insideQuotes } from "@/shared/lib/quotes";
import layout from "@/shared/styles/layout.module.css";
import { Checkbox } from "@/shared/ui/Checkbox";
import { isFileable } from "@/features/documents/api/caseFilingApi";
import type { FilingSelection } from "@/features/documents/hooks/useFilingSelection";
import { maxSelected } from "@/features/documents/lib/selection";
import styles from "./SeveralDocuments.module.css";

/**
 * Props of {@link SelectToFile}.
 */
export interface SelectToFileProps {
    /** The row of the register. */
    readonly item: DocumentListItemDto;
    /** The chosen documents. */
    readonly selection: FilingSelection;
}

/**
 * The check box that chooses a completed document of the register to put into a case together with others.
 * @param props The props.
 * @returns The check box, or nothing for a document that cannot be put into a case.
 */
export function SelectToFile({ item, selection }: SelectToFileProps) {
    const { t } = useLingui();
    if (!isFileable(item)) {
        return null;
    }

    const title = insideQuotes(item.title);
    const checked = selection.items.some((other) => other.id === item.id);
    return (
        <Checkbox
            className={styles.select}
            checked={checked}
            disabled={!checked && selection.items.length >= maxSelected}
            onChange={(event) => (event.currentTarget.checked ? selection.add([item]) : selection.remove([item.id]))}
        >
            <span className={layout.visuallyHidden}>{t`Вибрати документ «${title}»`}</span>
        </Checkbox>
    );
}
