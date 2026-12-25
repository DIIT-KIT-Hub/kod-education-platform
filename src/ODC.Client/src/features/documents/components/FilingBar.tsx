import { useLingui } from "@lingui/react/macro";
import { FolderInput } from "lucide-react";
import { useState } from "react";
import type { DocumentListItemDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Checkbox } from "@/shared/ui/Checkbox";
import { isFileable } from "@/features/documents/api/caseFilingApi";
import type { FilingSelection } from "@/features/documents/hooks/useFilingSelection";
import { maxSelected } from "@/features/documents/lib/selection";
import { FileIntoCaseDialog } from "./FileIntoCaseDialog";
import styles from "./SeveralDocuments.module.css";

/**
 * Props of {@link FilingBar}.
 */
export interface FilingBarProps {
    /** The rows on the screen. */
    readonly rows: readonly DocumentListItemDto[];
    /** The chosen documents. */
    readonly selection: FilingSelection;
}

/**
 * The bar over the register that puts several completed documents into one case.
 * @param props The props.
 * @returns The bar with its dialog.
 */
export function FilingBar({ rows, selection }: FilingBarProps) {
    const { t } = useLingui();
    // The documents as they were chosen when the dialog opened: those already done leave the selection under it.
    const [opened, setOpened] = useState<{ readonly items: readonly DocumentListItemDto[]; readonly round: number } | null>(null);
    const [shown, setShown] = useState(false);
    const available = rows.filter(isFileable);
    const { items } = selection;
    const count = items.length;
    const most = maxSelected;
    const allChosen = available.length > 0 && available.every((row) => items.some((item) => item.id === row.id));

    return (
        <>
            <div className={styles.bar} role="group" aria-label={t`Покласти документи до справи`}>
                {available.length > 0 ? (
                    <Checkbox
                        checked={allChosen}
                        disabled={!allChosen && count >= most}
                        onChange={(event) =>
                            event.currentTarget.checked ? selection.add(available) : selection.remove(available.map((row) => row.id))
                        }
                    >
                        {t`Вибрати всі на сторінці`}
                    </Checkbox>
                ) : (
                    <span className={layout.textSm}>{t`На цій сторінці немає завершених документів.`}</span>
                )}
                <span className={[layout.textSm, layout.muted].join(" ")} role="status">
                    {count > 0 ? t`Вибрано: ${count} з ${most}` : t`Виберіть завершені документи.`}
                </span>
                {count > 0 && (
                    <div className={styles.actions}>
                        <Button
                            variant="secondary"
                            size="sm"
                            icon={FolderInput}
                            onClick={() => {
                                setOpened({ items, round: (opened?.round ?? 0) + 1 });
                                setShown(true);
                            }}
                        >
                            {t`Покласти вибрані до справи`}
                        </Button>
                    </div>
                )}
            </div>
            {opened && (
                <FileIntoCaseDialog
                    key={opened.round}
                    open={shown}
                    documents={opened.items}
                    onDone={selection.remove}
                    onClose={() => setShown(false)}
                />
            )}
        </>
    );
}
