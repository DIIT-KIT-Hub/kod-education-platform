import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { X } from "lucide-react";
import { useRef, useState } from "react";
import type { DocumentListItemDto } from "@/shared/api/schema";
import { documentStatusNames, numberLabel } from "@/shared/i18n/display";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Dialog } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Pager } from "@/shared/ui/Pager";
import { SearchInput } from "@/shared/ui/SearchInput";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { appealsApi, linkableDocumentsQuery } from "@/features/appeals/api/appealsApi";
import { useAppealChange } from "@/features/appeals/hooks/useAppealChange";
import styles from "./appeals.module.css";
import type { AppealChangeProps } from "./AssignDialog";

/** The shortest text the documents are looked for by. */
const minTermLength = 2;

/** How many found documents are shown at once. */
const pageSize = 10;

/**
 * Props of {@link LinkDocumentDialog}.
 */
export interface LinkDocumentDialogProps extends AppealChangeProps {
    /** Whether the document is the answer; otherwise it is added to the appeal. */
    readonly isAnswer: boolean;
}

/**
 * Chooses a document of the cabinet as the answer to an appeal or adds one to it, found by a part of the name or the
 * number among the documents the person sees.
 * @param props The props.
 * @returns The dialog.
 */
export function LinkDocumentDialog({ appeal, isAnswer, open, onClose }: LinkDocumentDialogProps) {
    const { t } = useLingui();
    const run = useAppealChange();
    const place = useRef<HTMLDivElement>(null);
    const [term, setTerm] = useState("");
    const [page, setPage] = useState(1);
    const [chosen, setChosen] = useState<DocumentListItemDto | null>(null);
    const [saving, setSaving] = useState(false);
    const searching = open && chosen === null && term.length >= minTermLength;
    const found = useQuery({ ...linkableDocumentsQuery(term, page, pageSize), enabled: searching });
    const documents = found.data?.items ?? [];

    /**
     * Takes a document, or none to look for another. The pressed button goes away with it, so the keyboard moves to what
     * stands in its place: the button that takes the document off, or the search.
     * @param document The document, or null.
     */
    function choose(document: DocumentListItemDto | null): void {
        setChosen(document);
        requestAnimationFrame(() => place.current?.querySelector<HTMLElement>("input, button")?.focus());
    }

    /**
     * Links the chosen document.
     */
    async function save(): Promise<void> {
        if (!chosen || saving) {
            return;
        }

        setSaving(true);
        const outcome = isAnswer
            ? await run(() => appealsApi.linkAnswer(appeal.id, chosen.id, appeal.revision), t`Документ-відповідь обрано`)
            : await run(() => appealsApi.linkFile(appeal.id, chosen.id, appeal.revision), t`Документ додано до звернення`);
        setSaving(false);
        if (outcome !== "failed") {
            onClose();
        }
    }

    return (
        <Dialog
            open={open}
            onClose={onClose}
            locked={saving}
            title={isAnswer ? t`Обрати документ-відповідь` : t`Додати документ до звернення`}
            description={
                isAnswer
                    ? t`Оберіть документ організації, не вхідний. Коли його підпишуть, звернення отримає статус «Відповідь надано».`
                    : t`Оберіть зареєстрований вхідний документ, наприклад лист заявника. Виконавець звернення теж зможе його відкрити.`
            }
            actions={
                <>
                    <Button variant="secondary" disabled={saving} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button busy={saving} disabled={chosen === null} onClick={() => void save()}>
                        {isAnswer ? t`Обрати документ` : t`Додати документ`}
                    </Button>
                </>
            }
        >
            <div ref={place} className={layout.stack}>
                {chosen ? (
                    <div className={styles.document}>
                        <FoundDocument document={chosen} />
                        <Button variant="ghost" size="sm" iconOnly icon={X} disabled={saving} onClick={() => choose(null)}>
                            {t`Обрати інший документ`}
                        </Button>
                    </div>
                ) : (
                    <Field label={t`Документ`} hint={t`Щонайменше два символи назви або номера. Пошук — серед документів, які Ви бачите.`}>
                        {(ids) => (
                            <SearchInput
                                id={ids.id}
                                labelled
                                value={term}
                                placeholder={t`Назва або реєстраційний номер`}
                                onSearch={(value) => {
                                    setTerm(value);
                                    setPage(1);
                                }}
                            />
                        )}
                    </Field>
                )}
                {searching && found.isPending && <SkeletonList rows={3} media="none" />}
                {searching && found.data && documents.length === 0 && (
                    <p className={layout.muted} role="status">
                        {t`Документів не знайдено`}
                    </p>
                )}
                {searching && documents.length > 0 && (
                    <ul className={styles.results} aria-label={t`Знайдені документи`}>
                        {documents.map((item) => (
                            <li key={item.id}>
                                <button type="button" onClick={() => choose(item)}>
                                    <FoundDocument document={item} />
                                </button>
                            </li>
                        ))}
                    </ul>
                )}
                {searching && found.data && <Pager page={page} pageSize={pageSize} totalCount={found.data.totalCount} onPage={setPage} />}
            </div>
        </Dialog>
    );
}

/**
 * A document in the window: its name, number and status.
 * @param props The document.
 * @returns The lines.
 */
function FoundDocument({ document }: { readonly document: DocumentListItemDto }) {
    const { t } = useLingui();
    return (
        <span className={styles.documentText}>
            <span className={layout.strong}>{document.title}</span>
            <span className={[layout.textSm, layout.muted].join(" ")}>
                {t(numberLabel(document.registrationNumber))} · {t(documentStatusNames[document.status])}
            </span>
        </span>
    );
}
