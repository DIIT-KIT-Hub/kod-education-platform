import { useLingui } from "@lingui/react/macro";
import { FilePlus2, FileSymlink, X } from "lucide-react";
import { useState } from "react";
import { Link } from "react-router";
import type { AppealDocumentDto, AppealDto } from "@/shared/api/schema";
import { documentStatusNames, numberLabel } from "@/shared/i18n/display";
import { pageOf } from "@/shared/lib/pagedList";
import { insideQuotes } from "@/shared/lib/quotes";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { Pager } from "@/shared/ui/Pager";
import { appealsApi } from "@/features/appeals/api/appealsApi";
import { useAppealChange } from "@/features/appeals/hooks/useAppealChange";
import { isOpen, maxFiles } from "@/features/appeals/lib/appeals";
import styles from "./appeals.module.css";

/** How many documents of an appeal are shown at once. */
const pageSize = 10;

/**
 * Props of the cards of documents.
 */
export interface AppealDocumentsProps {
    /** The appeal. */
    readonly appeal: AppealDto;
    /** Opens the search of documents. */
    readonly onChoose: () => void;
}

/**
 * The document that answers an appeal: chosen among those of the cabinet, it settles the appeal once it is signed.
 * @param props The props.
 * @returns The card.
 */
export function AppealAnswer({ appeal, onChoose }: AppealDocumentsProps) {
    const { t } = useLingui();
    const run = useAppealChange();
    const [busy, setBusy] = useState(false);
    const { answer, rights } = appeal;

    /**
     * Takes the answer back.
     */
    async function remove(): Promise<void> {
        setBusy(true);
        await run(() => appealsApi.unlinkAnswer(appeal.id, appeal.revision), t`Документ-відповідь прибрано`);
        setBusy(false);
    }

    return (
        <Card
            title={t`Відповідь`}
            actions={
                rights.canAnswer &&
                answer === null && (
                    <Button variant="secondary" size="sm" icon={FileSymlink} onClick={onChoose}>
                        {t`Обрати документ`}
                    </Button>
                )
            }
        >
            {answer ? (
                <ul className={styles.documents}>
                    <AppealDocument document={answer} busy={busy} onRemove={rights.canAnswer ? () => void remove() : null} />
                </ul>
            ) : (
                <p className={[styles.text, layout.muted].join(" ")}>
                    {isOpen(appeal)
                        ? t`Створіть відповідь у розділі «Документи» та оберіть її тут. Після підписання строк буде виконано.`
                        : t`Документа-відповіді немає.`}
                </p>
            )}
        </Card>
    );
}

/**
 * The documents added to an appeal: its scan and whatever else belongs to it.
 * @param props The props.
 * @returns The card.
 */
export function AppealFiles({ appeal, onChoose }: AppealDocumentsProps) {
    const { t } = useLingui();
    const run = useAppealChange();
    const [removing, setRemoving] = useState<string | null>(null);
    const [page, setPage] = useState(1);
    const { files, rights } = appeal;
    const shown = pageOf(files, page, pageSize);

    /**
     * Takes a document off the appeal after a question.
     * @param document The document.
     */
    async function remove(document: AppealDocumentDto): Promise<void> {
        const agreed = await confirm({
            title: t`Прибрати документ зі звернення?`,
            text: t`Сам документ залишиться в кабінеті. Виконавець більше не бачитиме його через це звернення.`,
            confirmText: t`Прибрати документ`,
        });
        if (!agreed) {
            return;
        }

        setRemoving(document.id);
        await run(() => appealsApi.unlinkFile(appeal.id, document.id, appeal.revision), t`Документ прибрано зі звернення`);
        setRemoving(null);
    }

    return (
        <Card
            title={t`Документи звернення`}
            actions={
                rights.canLinkFiles &&
                files.length < maxFiles && (
                    <Button variant="secondary" size="sm" icon={FilePlus2} onClick={onChoose}>
                        {t`Додати документ`}
                    </Button>
                )
            }
        >
            {files.length === 0 ? (
                <p className={[styles.text, layout.muted].join(" ")}>{t`Документів ще не додано.`}</p>
            ) : (
                <>
                    <ul className={styles.documents}>
                        {shown.items.map((file) => (
                            <AppealDocument
                                key={file.id}
                                document={file}
                                busy={removing === file.id}
                                onRemove={rights.canLinkFiles ? () => void remove(file) : null}
                            />
                        ))}
                    </ul>
                    <Pager page={shown.page} pageSize={pageSize} totalCount={shown.totalCount} onPage={setPage} />
                </>
            )}
        </Card>
    );
}

/**
 * Props of {@link AppealDocument}.
 */
interface AppealDocumentProps {
    /** The document. */
    readonly document: AppealDocumentDto;
    /** Whether it is being taken off. */
    readonly busy: boolean;
    /** Takes it off; null when the reader may not. */
    readonly onRemove: (() => void) | null;
}

/**
 * A document of an appeal: a link for whoever sees it, else its number alone.
 * @param props The props.
 * @returns The row.
 */
function AppealDocument({ document, busy, onRemove }: AppealDocumentProps) {
    const { t } = useLingui();
    const number = t(numberLabel(document.number));
    const name = insideQuotes(document.title ?? number);
    return (
        <li className={styles.document}>
            <span className={styles.documentText}>
                {document.canOpen ? (
                    <Link className={layout.link} to={`/documents/${document.id}`}>
                        {document.title ?? number}
                    </Link>
                ) : (
                    <span className={layout.strong}>{t`Документ Вам недоступний`}</span>
                )}
                <span className={[layout.textSm, layout.muted].join(" ")}>{number}</span>
            </span>
            <Badge>{t(documentStatusNames[document.status])}</Badge>
            {onRemove && (
                <Button variant="ghost" size="sm" iconOnly icon={X} busy={busy} onClick={onRemove}>
                    {t`Прибрати документ «${name}»`}
                </Button>
            )}
        </li>
    );
}
