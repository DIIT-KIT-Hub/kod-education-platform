import { useLingui } from "@lingui/react/macro";
import type { DocumentListItemDto } from "@/shared/api/schema";
import { insideQuotes } from "@/shared/lib/quotes";
import layout from "@/shared/styles/layout.module.css";
import { Checkbox } from "@/shared/ui/Checkbox";
import type { DocumentSelection } from "@/features/documents/hooks/useDocumentSelection";
import { askedOf, maxSelected } from "@/features/documents/lib/selection";
import styles from "./SeveralDocuments.module.css";

/**
 * Props of {@link SelectDocument}.
 */
export interface SelectDocumentProps {
    /** The row of the register. */
    readonly item: DocumentListItemDto;
    /** The chosen documents. */
    readonly selection: DocumentSelection;
}

/**
 * The check box that chooses a document of the register to act on together with others.
 * @param props The props.
 * @returns The check box, or nothing for a document that lets the person do nothing now.
 */
export function SelectDocument({ item, selection }: SelectDocumentProps) {
    const { t } = useLingui();
    if (askedOf(item) === null) {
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
