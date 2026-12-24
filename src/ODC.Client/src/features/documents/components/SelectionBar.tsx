import { useLingui } from "@lingui/react/macro";
import { BookOpenCheck, Signature, Stamp, X } from "lucide-react";
import { useState } from "react";
import type { DocumentListItemDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Checkbox } from "@/shared/ui/Checkbox";
import type { DocumentSelection } from "@/features/documents/hooks/useDocumentSelection";
import { askedOf, commonRole, maxSelected, type AskedRole } from "@/features/documents/lib/selection";
import { SeveralDecisionsDialog } from "./SeveralDecisionsDialog";
import styles from "./SeveralDocuments.module.css";
import { SeveralSigningDialog } from "./SeveralSigningDialog";

/**
 * Props of {@link SelectionBar}.
 */
export interface SelectionBarProps {
    /** The rows on the screen. */
    readonly rows: readonly DocumentListItemDto[];
    /** The chosen documents. */
    readonly selection: DocumentSelection;
}

/**
 * The window opened for the chosen documents, as they were chosen: the register may change under it.
 */
interface Opened {
    /** What is done with them. */
    readonly role: AskedRole;
    /** The documents. */
    readonly items: readonly DocumentListItemDto[];
    /** Whether it is shown; a closed one keeps its place, so the focus returns to the page. */
    readonly shown: boolean;
    /** Its number: every opening starts anew. */
    readonly round: number;
}

/**
 * The bar over the register that acts on several documents: «select all on this page», how many are chosen and the action
 * every chosen document allows now.
 * @param props The props.
 * @returns The bar with the windows it opens, or nothing while no document can be acted on.
 */
export function SelectionBar({ rows, selection }: SelectionBarProps) {
    const { t } = useLingui();
    const [opened, setOpened] = useState<Opened | null>(null);
    const available = rows.filter((row) => askedOf(row) !== null);
    const { items } = selection;
    const isChosen = (row: DocumentListItemDto) => items.some((item) => item.id === row.id);
    const role = commonRole(items);
    const count = items.length;
    const most = maxSelected;
    const full = count >= maxSelected;
    const allChosen = available.length > 0 && available.every(isChosen);

    /**
     * Opens the window of the action for the chosen documents.
     * @param chosenRole The action.
     */
    function open(chosenRole: AskedRole): void {
        setOpened((previous) => ({ role: chosenRole, items, shown: true, round: (previous?.round ?? 0) + 1 }));
    }

    /**
     * Closes the window.
     */
    function close(): void {
        setOpened((previous) => previous && { ...previous, shown: false });
    }

    const dialog = opened && {
        open: opened.shown,
        items: opened.items,
        onDone: selection.remove,
        onClose: close,
    };

    return (
        <>
            {(available.length > 0 || count > 0) && (
                <div className={styles.bar} role="group" aria-label={t`Дії з кількома документами`}>
                    {available.length > 0 && (
                        <Checkbox
                            checked={allChosen}
                            disabled={!allChosen && full}
                            onChange={(event) =>
                                event.currentTarget.checked ? selection.add(available) : selection.remove(available.map((row) => row.id))
                            }
                        >
                            {t`Вибрати всі на сторінці`}
                        </Checkbox>
                    )}
                    <span className={[layout.textSm, layout.muted].join(" ")} role="status">
                        {count > 0 && t`Вибрано: ${count} з ${most}`}
                    </span>
                    {count > 0 && (
                        <div className={styles.actions}>
                            <Button variant="ghost" size="sm" icon={X} onClick={selection.clear}>
                                {t`Зняти вибір`}
                            </Button>
                            {role === "Sign" && (
                                <Button variant="secondary" size="sm" icon={Signature} onClick={() => open("Sign")}>
                                    {t`Підписати вибрані`}
                                </Button>
                            )}
                            {role === "Approve" && (
                                <Button variant="secondary" size="sm" icon={Stamp} onClick={() => open("Approve")}>
                                    {t`Погодити вибрані`}
                                </Button>
                            )}
                            {role === "Acknowledge" && (
                                <Button variant="secondary" size="sm" icon={BookOpenCheck} onClick={() => open("Acknowledge")}>
                                    {t`Ознайомитися з вибраними`}
                                </Button>
                            )}
                        </div>
                    )}
                    {count > 0 && role === null && (
                        <p className={[styles.hint, layout.textSm, layout.muted].join(" ")}>
                            {t`Вибрані документи потребують різних дій. Залиште ті, що чекають на одне: підпис, погодження або ознайомлення.`}
                        </p>
                    )}
                    {full && (
                        <p className={[styles.hint, layout.textSm, layout.muted].join(" ")}>
                            {t`Одночасно можна вибрати не більше ${most} документів.`}
                        </p>
                    )}
                </div>
            )}
            {opened?.role === "Sign" && dialog && <SeveralSigningDialog key={opened.round} {...dialog} />}
            {opened && opened.role !== "Sign" && dialog && (
                <SeveralDecisionsDialog key={opened.round} role={opened.role} {...dialog} />
            )}
        </>
    );
}
