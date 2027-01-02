import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { FilePlus2, X } from "lucide-react";
import { useRef, useState } from "react";
import type { DealRoomDocumentCandidateDto } from "@/shared/api/schema";
import { documentStatusNames, numberLabel } from "@/shared/i18n/display";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Checkbox } from "@/shared/ui/Checkbox";
import { Dialog } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { SearchInput } from "@/shared/ui/SearchInput";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { dealCandidatesQuery, dealsApi, minSearch } from "@/features/deals/api/dealsApi";
import { useDealChange } from "@/features/deals/hooks/useDealChange";
import styles from "./deals.module.css";

/**
 * Props of {@link AddDocumentDialog}.
 */
export interface AddDocumentDialogProps {
    /** The deal. */
    readonly roomId: string;
    /** Closes the dialog. */
    readonly onClose: () => void;
}

/**
 * Puts a document of the cabinet into a deal. Of a draft the person says whether the others see it before it is sent.
 * @param props The props.
 * @returns The dialog.
 */
export function AddDocumentDialog({ roomId, onClose }: AddDocumentDialogProps) {
    const { t } = useLingui();
    const run = useDealChange();
    const place = useRef<HTMLDivElement>(null);
    const [term, setTerm] = useState("");
    const [chosen, setChosen] = useState<DealRoomDocumentCandidateDto | null>(null);
    const [showsDraft, setShowsDraft] = useState(false);
    const [saving, setSaving] = useState(false);
    const searching = chosen === null && term.length >= minSearch;
    const found = useQuery({ ...dealCandidatesQuery(roomId, term), enabled: searching });

    /**
     * Takes a document, or none to look for another. The pressed button goes away with it, so the focus moves to what
     * stands in its place.
     * @param document The document, or null.
     */
    function choose(document: DealRoomDocumentCandidateDto | null): void {
        setChosen(document);
        setShowsDraft(false);
        requestAnimationFrame(() => place.current?.querySelector<HTMLElement>("input, button")?.focus());
    }

    /**
     * Adds the chosen document.
     */
    async function save(): Promise<void> {
        if (!chosen || saving) {
            return;
        }

        setSaving(true);
        const saved = await run(
            () => dealsApi.addDocument(roomId, chosen.documentId, chosen.status === "Draft" && showsDraft),
            t`Документ додано до угоди`,
        );
        setSaving(false);
        if (saved) {
            onClose();
        }
    }

    return (
        <Dialog
            open
            onClose={onClose}
            locked={saving}
            title={t`Додати документ до угоди`}
            description={t`Усі учасники угоди, гості теж, зможуть прочитати надісланий документ з усіма додатками.`}
            actions={
                <>
                    <Button variant="secondary" disabled={saving} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button icon={FilePlus2} busy={saving} disabled={chosen === null} onClick={() => void save()}>
                        {t`Додати документ`}
                    </Button>
                </>
            }
        >
            <div ref={place} className={layout.stack}>
                {chosen ? (
                    <div className={styles.sheet}>
                        <FoundDocument document={chosen} />
                        <Button variant="ghost" iconOnly icon={X} disabled={saving} onClick={() => choose(null)}>
                            {t`Обрати інший документ`}
                        </Button>
                    </div>
                ) : (
                    <Field
                        label={t`Документ`}
                        hint={t`Щонайменше два символи назви або номера. Пошук — серед документів, якими Ви керуєте або які створили.`}
                    >
                        {(ids) => <SearchInput {...ids} labelled value={term} placeholder={t`Назва або номер`} onSearch={setTerm} />}
                    </Field>
                )}
                {chosen?.status === "Draft" && (
                    <Checkbox
                        checked={showsDraft}
                        disabled={saving}
                        hint={t`Без цієї позначки учасники побачать документ, коли його надішлють за маршрутом.`}
                        onChange={(event) => setShowsDraft(event.target.checked)}
                    >
                        {t`Показати чернетку учасникам угоди`}
                    </Checkbox>
                )}
                {searching && found.isPending && <SkeletonList rows={3} media="none" />}
                {searching && found.data?.length === 0 && (
                    <p className={layout.muted} role="status">
                        {t`Документів не знайдено`}
                    </p>
                )}
                {searching && found.data && found.data.length > 0 && (
                    <ul className={styles.results} aria-label={t`Знайдені документи`}>
                        {found.data.map((item) => (
                            <li key={item.documentId}>
                                <button type="button" onClick={() => choose(item)}>
                                    <FoundDocument document={item} />
                                </button>
                            </li>
                        ))}
                    </ul>
                )}
            </div>
        </Dialog>
    );
}

/**
 * A document in the window: its title, number and status.
 * @param props The document.
 * @returns The lines.
 */
function FoundDocument({ document }: { readonly document: DealRoomDocumentCandidateDto }) {
    const { t } = useLingui();
    return (
        <span className={styles.sheetText}>
            <span className={layout.strong}>{document.title}</span>
            <span className={[layout.textSm, layout.muted].join(" ")}>
                {t(numberLabel(document.registrationNumber))} · {t(documentStatusNames[document.status])}
            </span>
        </span>
    );
}
