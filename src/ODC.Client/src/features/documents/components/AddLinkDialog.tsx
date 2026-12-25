import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { X } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { DocumentLinkKind, DocumentListItemDto } from "@/shared/api/schema";
import { documentLinkNames, numberLabel } from "@/shared/i18n/display";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Dialog } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Pager } from "@/shared/ui/Pager";
import { SearchInput } from "@/shared/ui/SearchInput";
import { Select } from "@/shared/ui/Select";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { documentKeys, documentListQuery } from "@/features/documents/api/documentsApi";
import { documentLinksApi } from "@/features/documents/api/documentTypesApi";
import styles from "./DocumentLinks.module.css";
import picker from "./RouteField.module.css";

/** The kinds in the order of the list; only the cabinet itself links an act of annulment to its document. */
const kinds = (Object.keys(documentLinkNames) as DocumentLinkKind[]).filter((kind) => kind !== "Annuls");

/** The shortest text the documents are looked for by. */
const minTermLength = 2;

/** How many found documents are shown at once. */
const pageSize = 10;

/**
 * Props of {@link AddLinkDialog}.
 */
export interface AddLinkDialogProps {
    /** The document the link is added to. */
    readonly documentId: string;
    /** Whether the window is open. */
    readonly open: boolean;
    /** Closes it. */
    readonly onClose: () => void;
}

/**
 * Links a document to another one: how they are related and which one it is, found by a part of the name or the number
 * among the documents the person sees.
 * @param props The props.
 * @returns The window.
 */
export function AddLinkDialog({ documentId, open, onClose }: AddLinkDialogProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [kind, setKind] = useState<DocumentLinkKind>("Related");
    const [term, setTerm] = useState("");
    const [page, setPage] = useState(1);
    const [chosen, setChosen] = useState<DocumentListItemDto | null>(null);
    const [saving, setSaving] = useState(false);
    const searching = open && chosen === null && term.length >= minTermLength;
    const found = useQuery({
        ...documentListQuery({ scope: "Accessible", search: term, page, pageSize, descending: false }),
        enabled: searching,
    });
    const candidates = (found.data?.items ?? []).filter((item) => item.id !== documentId);

    /**
     * Closes the window and forgets what was chosen in it.
     */
    function close(): void {
        setKind("Related");
        setTerm("");
        setPage(1);
        setChosen(null);
        onClose();
    }

    /**
     * Adds the link.
     */
    async function save(): Promise<void> {
        if (!chosen || saving) {
            return;
        }

        setSaving(true);
        try {
            await documentLinksApi.add(documentId, chosen.id, kind);
            await queryClient.invalidateQueries({ queryKey: documentKeys.all });
            toast(t`Документи пов'язано`);
            close();
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося пов'язати документи. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setSaving(false);
        }
    }

    return (
        <Dialog
            open={open}
            onClose={close}
            locked={saving}
            title={t`Пов'язати документ`}
            actions={
                <>
                    <Button variant="ghost" disabled={saving} onClick={close}>
                        {t`Скасувати`}
                    </Button>
                    <Button busy={saving} disabled={chosen === null} onClick={() => void save()}>
                        {t`Пов'язати`}
                    </Button>
                </>
            }
        >
            <div className={layout.stack}>
                <Field label={t`Цей документ`}>
                    {(ids) => (
                        <Select
                            {...ids}
                            value={kind}
                            onChange={(value) => setKind(value as DocumentLinkKind)}
                            options={kinds.map((item) => ({ value: item, label: t(documentLinkNames[item].outgoing) }))}
                        />
                    )}
                </Field>
                {chosen ? (
                    <div className={styles.chosen}>
                        <FoundDocument document={chosen} />
                        <Button variant="ghost" size="sm" iconOnly icon={X} disabled={saving} onClick={() => setChosen(null)}>
                            {t`Обрати інший документ`}
                        </Button>
                    </div>
                ) : (
                    <Field label={t`Документ`} hint={t`Щонайменше два символи назви або номера. Пошук — серед документів, які Ви бачите.`}>
                        {(ids) => (
                            <SearchInput
                                id={ids.id}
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
                {searching && found.data && candidates.length === 0 && (
                    <p className={picker.noResults} role="status">
                        {t`Документів не знайдено`}
                    </p>
                )}
                {searching && candidates.length > 0 && (
                    <ul className={picker.results} aria-label={t`Знайдені документи`}>
                        {candidates.map((item) => (
                            <li key={item.id}>
                                <button type="button" onClick={() => setChosen(item)}>
                                    <FoundDocument document={item} />
                                </button>
                            </li>
                        ))}
                    </ul>
                )}
                {searching && found.data && (
                    <Pager page={page} pageSize={pageSize} totalCount={found.data.totalCount} onPage={setPage} />
                )}
            </div>
        </Dialog>
    );
}

/**
 * A document in the window: its name, number and type.
 * @param props The document.
 * @returns The lines.
 */
function FoundDocument({ document }: { readonly document: DocumentListItemDto }) {
    const { t } = useLingui();
    return (
        <span className={styles.found}>
            <span className={layout.strong}>{document.title}</span>
            <span className={[layout.textSm, layout.muted].join(" ")}>
                {t(numberLabel(document.registrationNumber))} · {document.type.name}
            </span>
        </span>
    );
}
